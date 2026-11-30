using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using TL;
using WTelegram;

namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Default Telegram folder message search implementation.</summary>
public sealed class FolderMessageSearchService : IFolderMessageSearchService, IDisposable {
    private readonly TelegramClientOptions options;
    private readonly SemaphoreSlim searchSemaphore;
    private readonly ConcurrentDictionary<string, CachedSearch> searches = new();
    private readonly Lock clientLock = new();
    private readonly Lock cacheLock = new();
    private bool disposed;

    private Client? Client {
        get {
            lock (this.clientLock)
            {
                if (field is not null || this.disposed)
                {
                    return field;
                }

                Client telegram = new(ConfigureClient);
                if (telegram.UserId == 0)
                {
                    telegram.Dispose();
                    return null;
                }

                return field = telegram;
            }
        }
    }

    /// <summary>Creates a folder message search service.</summary>
    public FolderMessageSearchService(TelegramClientOptions options)
    {
        this.options = options;
        this.searchSemaphore = new SemaphoreSlim(Math.Max(1, options.MaxParallelSearches));
    }

    /// <inheritdoc/>
    public async Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await SearchCoreAsync(request, cancellationToken);
        }
        catch (RpcException exception) when (exception.Code == 401)
        {
            return FolderSearchResult.NotAuthorized();
        }
        catch (Exception exception) when (exception is RpcException or WTException)
        {
            this.options.Warning?.Invoke($"Telegram search failed ({GetSafeError(exception)}).");
            return FolderSearchResult.TelegramError();
        }
    }

    private async Task<FolderSearchResult> SearchCoreAsync(FolderSearchRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FolderSearchResult? error = ValidateClientSettings();
        if (error is not null)
        {
            return error;
        }

        Client? telegram = this.Client;
        if (telegram is null)
        {
            return FolderSearchResult.NotAuthorized();
        }

        await telegram.ConnectAsync();
        Messages_DialogFilters requestResult = await telegram.Messages_GetDialogFilters();

        DialogFilterBase[] tgFolders = [.. requestResult.filters.Where(f => f?.Title?.text?.Trim().Equals(request.FolderTitle.Trim(), StringComparison.OrdinalIgnoreCase) == true)];
        
        if (tgFolders.Length == 0) {
            return FolderSearchResult.FolderNotFound([.. requestResult.filters.Select(f => f?.Title?.text ?? "").Distinct(StringComparer.Ordinal)]);
        }

        if (tgFolders.Length > 1) {
            this.options.Warning?.Invoke($"Multiple Telegram folders have the name '{request.FolderTitle}'. Using the first one.");
        }

        ConcurrentQueue<string> warnings = new();
        DialogFilterBase filterObject = tgFolders.First();
        IReadOnlyList<InputPeer> peers = await ResolvePeersAsync(
            filterObject,
            warnings,
            cancellationToken);
        SearchResultAccumulator found = new(request.MaxMatches);
        var complete = true;

        IEnumerable<Task> tasks = peers.Select(peer => SearchPeerAsync(
            peer,
            request,
            found,
            warnings,
            cancellationToken));
        await Task.WhenAll(tasks);
        string[] warningList = [.. warnings];
        if (warningList.Length > 0)
        {
            complete = false;
        }

        if (found.Truncated)
        {
            complete = false;
        }

        var searchId = Guid.NewGuid().ToString("N");
        CachedSearch cached = new(searchId, found.GetOrdered(), warningList, found.Truncated, complete);
        Store(searchId, cached);

        return FolderSearchResult.Success(CreatePage(cached, 0, request.PageSize));
    }

    /// <inheritdoc/>
    public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, int pageSize, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EvictExpired();
        if (!this.searches.TryGetValue(searchId, out CachedSearch? cached))
        {
            return Task.FromResult(FolderSearchResult.CursorExpired());
        }

        cached.Touch();
        return Task.FromResult(FolderSearchResult.Success(CreatePage(cached, offset, pageSize)));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (this.clientLock)
        {
            this.disposed = true;
            this.Client?.Dispose();
        }

        this.searchSemaphore.Dispose();
    }

    private FolderSearchResult? ValidateClientSettings()
    {
        return (File.Exists(this.options.SessionPathName), this.options.ApiId, TelegramClientOptions.NormalizeApiHash(this.options.ApiHash)) switch
        {
            (false, _, _) => FolderSearchResult.NotAuthorized(),
            (_, <= 0, _) => FolderSearchResult.InvalidConfiguration("Telegram ApiId must be a positive number."),
            (_, _, null) => FolderSearchResult.InvalidConfiguration("Telegram ApiHash must contain exactly 32 hexadecimal characters."),
            _ => null
        };
    }

    internal string? ConfigureClient(string requestedValue)
    {
        return requestedValue switch
        {
            "api_id" => this.options.ApiId.ToString(CultureInfo.InvariantCulture),
            "api_hash" => this.options.ApiHash.Trim(),
            "phone_number" => this.options.Phone,
            "session_pathname" => this.options.SessionPathName,
            "verification_code" or "email_verification_code" or "password" => "",
            _ => null
        };
    }

    private async Task<IReadOnlyList<InputPeer>> ResolvePeersAsync(
        DialogFilterBase filter,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Client telegram = this.Client ?? throw new InvalidOperationException("Telegram client is not initialized.");
        var hasRules = HasRules(filter);
        Dictionary<(Type PeerType, long Id), InputPeer> result = CreateExplicitPeerMap(filter);

        if (hasRules)
        {
            Messages_Dialogs dialogs = await telegram.Messages_GetAllDialogs();
            foreach (Dialog dialog in dialogs.Dialogs.OfType<Dialog>())
            {
                if (ShouldExclude(dialog, filter))
                {
                    continue;
                }

                AddDialogPeerIfIncluded(dialogs, dialog, filter, result);
            }
        }

        InputPeer[] peers = [.. result.Values];
        return GetLinkSupportedPeers(peers, warnings);
    }

    internal static IReadOnlyList<InputPeer> GetLinkSupportedPeers(
        IEnumerable<InputPeer> peers,
        ConcurrentQueue<string> warnings)
    {
        InputPeer[] peerArray = [.. peers];
        var skippedCount = peerArray.Count(peer => !IsLinkSupportedPeer(peer));
        if (skippedCount > 0)
        {
            warnings.Enqueue($"Skipped {skippedCount} chats without public message links.");
        }

        return [.. peerArray.Where(IsLinkSupportedPeer)];
    }

    private static Dictionary<(Type PeerType, long Id), InputPeer> CreateExplicitPeerMap(DialogFilterBase filter)
    {
        IEnumerable<InputPeer> peers = GetPeers(filter, "IncludePeers")
            .Concat(GetPeers(filter, "PinnedPeers"));
        Dictionary<(Type PeerType, long Id), InputPeer> result = [];
        foreach (InputPeer peer in peers)
        {
            AddPeer(peer, result);
        }

        return result;
    }

    internal static void AddDialogPeerIfIncluded(
        Messages_Dialogs dialogs,
        Dialog dialog,
        DialogFilterBase filter,
        Dictionary<(Type PeerType, long Id), InputPeer> result)
    {
        switch (dialog.Peer)
        {
            case PeerChannel:
                AddChannelPeerIfIncluded(
                    FindChat(dialogs, dialog.Peer),
                    filter,
                    result);
                break;
            case PeerUser peerUser:
                AddUserPeerIfIncluded(FindUser(dialogs, peerUser), filter, result);
                break;
            case PeerChat peerChat when HasFlag(filter, "groups"):
                AddBasicGroupPeer(FindBasicGroup(dialogs, peerChat), result);
                break;
        }
    }

    private static void AddChannelPeerIfIncluded(
        Channel? channel,
        DialogFilterBase filter,
        Dictionary<(Type PeerType, long Id), InputPeer> result)
    {
        if (channel is null)
        {
            return;
        }

        var isBroadcastIncluded = HasFlag(filter, "broadcasts") && channel.IsChannel;
        var isGroupIncluded = HasFlag(filter, "groups") && channel.IsGroup;
        if (isBroadcastIncluded || isGroupIncluded)
        {
            AddPeer(new InputPeerChannel(channel.id, channel.access_hash), result);
        }
    }

    internal static void AddUserPeerIfIncluded(
        User? user,
        DialogFilterBase filter,
        Dictionary<(Type PeerType, long Id), InputPeer> result)
    {
        if (user is null)
        {
            return;
        }

        var isBot = user.flags.HasFlag(User.Flags.bot);
        var isContact = user.flags.HasFlag(User.Flags.contact);
        var isIncluded =
            (isBot && HasFlag(filter, "bots")) ||
            (!isBot && isContact && HasFlag(filter, "contacts")) ||
            (!isBot && !isContact && HasFlag(filter, "non_contacts"));
        if (isIncluded)
        {
            AddPeer(new InputPeerUser(user.id, user.access_hash), result);
        }
    }

    private static void AddBasicGroupPeer(
        Chat? chat,
        Dictionary<(Type PeerType, long Id), InputPeer> result)
    {
        if (chat is not null)
        {
            AddPeer(new InputPeerChat(chat.id), result);
        }
    }

    private static void AddPeer(
        InputPeer peer,
        Dictionary<(Type PeerType, long Id), InputPeer> result) => result.TryAdd((peer.GetType(), peer.ID), peer);

    private static User? FindUser(Messages_Dialogs dialogs, PeerUser peer)
    {
        return dialogs.users.Values
            .OfType<User>()
            .FirstOrDefault(user => user.id == peer.user_id);
    }

    private static Chat? FindBasicGroup(Messages_Dialogs dialogs, PeerChat peer)
    {
        return dialogs.chats.Values
            .OfType<Chat>()
            .FirstOrDefault(chat => chat.id == peer.chat_id);
    }

    private static bool IsLinkSupportedPeer(InputPeer peer) => peer is InputPeerChannel;

    private static TL.InputPeer[] GetPeers(DialogFilterBase filter, string propertyName)
    {
        return propertyName == "IncludePeers"
            ? filter.IncludePeers
            : filter.PinnedPeers;
    }

    private static bool HasFlag(DialogFilterBase filter, string name)
    {
        var flags = filter.GetType().GetField("flags")?.GetValue(filter);
        return flags?.ToString()?.Split(',').Select(v => v.Trim()).Contains(name) == true;
    }

    private static bool HasRules(DialogFilterBase filter)
    {
        return filter is DialogFilter dialogFilter &&
               (HasFlag(dialogFilter, "contacts") || HasFlag(dialogFilter, "non_contacts") ||
                HasFlag(dialogFilter, "groups") || HasFlag(dialogFilter, "broadcasts") ||
                HasFlag(dialogFilter, "bots") || HasFlag(dialogFilter, "exclude_muted") ||
                HasFlag(dialogFilter, "exclude_read") || HasFlag(dialogFilter, "exclude_archived") ||
                dialogFilter.exclude_peers?.Length > 0);
    }

    private async Task SearchPeerAsync(
        InputPeer peer,
        FolderSearchRequest request,
        SearchResultAccumulator found,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        await this.searchSemaphore.WaitAsync(cancellationToken);
        Client telegram = this.Client ?? throw new InvalidOperationException("Telegram client is not initialized.");

        try
        {
            IReadOnlyList<string> queries = request.MatchMode == MatchMode.All
                ? [request.Keywords.OrderByDescending(k => k.Length).First()]
                : request.Keywords;
            foreach (var query in queries)
            {
                await SearchQueryAsync(
                    peer,
                    query,
                    request,
                    found,
                    warnings,
                    cancellationToken);
            }
        }
        finally
        {
            this.searchSemaphore.Release();
        }
    }

    private async Task SearchQueryAsync(
        InputPeer peer,
        string query,
        FolderSearchRequest request,
        SearchResultAccumulator found,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        Client telegram = this.Client ?? throw new InvalidOperationException("Telegram client is not initialized.");
        var offsetId = 0;
        var queryMatchLimit = Math.Max(1, request.MaxMatches);
        var queryMatchCount = 0;
        HashSet<(long PeerId, int MessageId)> processedMessages = [];

        while (true)
        {
            Messages_MessagesBase? response = await SearchMessagesPageAsync(
                telegram,
                peer,
                query,
                request,
                offsetId,
                warnings,
                cancellationToken);
            if (response is null) {
                return;
            }

            foreach (Message message in response.Messages.OfType<Message>())
            {
                FoundMessage? foundMessage = CreateFoundMessage(response, peer, message, request, out (long PeerId, int MessageId) key);
                if (foundMessage is null || !processedMessages.Add(key))
                {
                    continue;
                }

                found.TryAdd(key.PeerId, key.MessageId, foundMessage);
                queryMatchCount++;
                if (queryMatchCount > queryMatchLimit)
                {
                    return;
                }
            }

            if (response.Messages.Length < 100)
            {
                return;
            }

            offsetId = GetNextOffset(response, offsetId);
            if (offsetId == 0) {
                return;
            }
        }
    }

    private static async Task<Messages_MessagesBase?> SearchMessagesPageAsync(
        Client telegram,
        InputPeer peer,
        string query,
        FolderSearchRequest request,
        int offsetId,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await TL.SchemaExtensions.Messages_Search(
                telegram,
                peer,
                query,
                null,
                GetTelegramLowerDate(request.From),
                GetTelegramUpperDate(request.To),
                offsetId,
                0,
                100,
                0,
                0,
                0,
                null,
                null,
                null,
                []);
        }
        catch (Exception exception) when (
            exception is not RpcException { Code: 401 } and
                (RpcException or WTException or IOException or SocketException or HttpRequestException or TimeoutException))
        {
            warnings.Enqueue($"Chat skipped: Telegram search failed ({GetSafeError(exception)}).");
            return null;
        }
    }

    private static int GetNextOffset(Messages_MessagesBase response, int currentOffset)
    {
        var nextOffset = response.Messages
            .OfType<Message>()
            .Select(message => (int?)message.id)
            .Min();
        return nextOffset is null || (currentOffset != 0 && nextOffset >= currentOffset) ? 0 : nextOffset.Value;
    }

    internal static DateTime GetTelegramLowerDate(DateTimeOffset from)
    {
        DateTime utcFrom = from.UtcDateTime;
        return utcFrom > DateTime.UnixEpoch
            ? utcFrom.AddSeconds(-1)
            : DateTime.UnixEpoch;
    }

    internal static DateTime GetTelegramUpperDate(DateTimeOffset to)
    {
        DateTime utcTo = to.UtcDateTime;
        DateTime maxSafeDate = DateTime.MaxValue.AddSeconds(-1);
        return utcTo < maxSafeDate
            ? utcTo.AddSeconds(1)
            : DateTime.MaxValue;
    }

    internal static FoundMessage? CreateFoundMessage(
        Messages_MessagesBase response,
        InputPeer peer,
        Message message,
        FolderSearchRequest request,
        out (long PeerId, int MessageId) key)
    {
        key = default;
        DateTimeOffset dateOffset = new(DateTime.SpecifyKind(message.date, DateTimeKind.Utc));
        if (dateOffset < request.From || dateOffset > request.To)
        {
            return null;
        }

        if (!MatchesAllKeywords(message, request))
        {
            return null;
        }

        Channel? channel = FindChat(response, peer);
        if (channel is null)
        {
            return null;
        }

        var text = message.message ?? "";
        var webPageUrl = GetWebPageUrl(message.media);
        IReadOnlyList<string> extracted = MessageLinkExtractor.Extract(text, message.entities, webPageUrl);
        if (string.IsNullOrEmpty(text) && extracted.Count == 0)
        {
            return null;
        }

        var link = MessageLinkBuilder.Build(
            GetFirstUsername(channel),
            channel.id,
            message.id,
            GetTopicId(message));
        if (link is null)
        {
            return null;
        }

        key = (channel.id, message.id);
        return new FoundMessage(link, channel.title, dateOffset, text, extracted);
    }

    private static bool MatchesAllKeywords(Message message, FolderSearchRequest request)
    {
        return request.MatchMode != MatchMode.All ||
               request.Keywords.All(keyword =>
                   (message.message ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static Channel? FindChat(Messages_MessagesBase response, InputPeer peer)
    {
        return peer is InputPeerChannel channelPeer
            ? response.UserOrChat(new PeerChannel { channel_id = channelPeer.channel_id }) as Channel
            : null;
    }

    private static Channel? FindChat(Messages_Dialogs dialogs, Peer peer) =>
        peer is PeerChannel ? dialogs.UserOrChat(peer) as Channel : null;

    private static bool ShouldExclude(Dialog dialog, DialogFilterBase filter)
    {
        if (HasFlag(filter, "exclude_muted") && dialog.notify_settings?.mute_until > DateTime.UtcNow)
        {
            return true;
        }

        if (HasFlag(filter, "exclude_read") && dialog.top_message <= dialog.read_inbox_max_id)
        {
            return true;
        }

        var excludePeers = filter.GetType().GetField("exclude_peers")?.GetValue(filter) as InputPeer[];
        return (excludePeers is not null && excludePeers.Any(p => p.ID == dialog.Peer.ID))
            || (HasFlag(filter, "exclude_archived") && dialog.folder_id == 1);
    }

    private static string GetFilterTitle(DialogFilterBase filter) => filter.Title?.text ?? "";

    private static string? GetWebPageUrl(MessageMedia? media)
    {
        return media is MessageMediaWebPage webPageMedia &&
            webPageMedia.webpage is WebPage page
            ? page.url
            : null;
    }

    private static int? GetTopicId(Message message)
    {
        if (message.reply_to is MessageReplyHeader header)
        {
            var flags = header.flags.ToString();
            if (flags.Contains("forum_topic"))
            {
                return header.reply_to_top_id > 0 ? header.reply_to_top_id : header.reply_to_msg_id;
            }
        }

        return null;
    }

    private static string? GetFirstUsername(Channel channel)
    {
        foreach (var item in channel.ActiveUsernames)
        {
            return item;
        }

        return channel.username;
    }

    private static string GetSafeError(Exception exception)
    {
        return exception is RpcException rpcException
            ? rpcException.Code == 420 ? "flood wait" : rpcException.Message
            : exception.GetType().Name;
    }

    private void Store(string searchId, CachedSearch cached)
    {
        lock (this.cacheLock)
        {
            EvictExpired();
            EvictOldestSearches();
            this.searches[searchId] = cached;
        }
    }

    private void EvictOldestSearches()
    {
        while (this.searches.Count >= Math.Max(1, this.options.SearchCacheCapacity))
        {
            CachedSearch? oldest = this.searches.Values
                .OrderBy(search => search.LastUsedUtcTicks)
                .FirstOrDefault();
            if (oldest is null)
            {
                break;
            }

            this.searches.TryRemove(oldest.SearchId, out _);
        }
    }

    private void EvictExpired()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow - this.options.SearchCacheTtl;
        foreach (KeyValuePair<string, CachedSearch> pair in this.searches)
        {
            if (pair.Value.LastUsedUtcTicks < cutoff.UtcTicks)
            {
                this.searches.TryRemove(pair.Key, out _);
            }
        }
    }

    private static FolderSearchPage CreatePage(CachedSearch cached, int offset, int pageSize)
    {
        var safeOffset = Math.Max(0, offset);
        var safeSize = Math.Clamp(pageSize, 1, 100);
        FoundMessage[] page = [.. cached.Messages.Skip(safeOffset).Take(safeSize)];
        return new FolderSearchPage(
            cached.SearchId,
            cached.Messages.Count,
            safeOffset,
            page,
            cached.Warnings,
            cached.Truncated,
            cached.Complete);
    }

    private sealed record FolderDescriptor(string Title, DialogFilterBase Filter);

    private sealed class CachedSearch
    {
        private long lastUsedUtcTicks;

        public CachedSearch(string searchId, IReadOnlyList<FoundMessage> messages, IReadOnlyList<string> warnings, bool truncated, bool complete)
        {
            this.SearchId = searchId;
            this.Messages = messages;
            this.Warnings = warnings;
            this.Truncated = truncated;
            this.Complete = complete;
            this.lastUsedUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        }

        public string SearchId { get; }
        public IReadOnlyList<FoundMessage> Messages { get; }
        public IReadOnlyList<string> Warnings { get; }
        public bool Truncated { get; }
        public bool Complete { get; }
        public long LastUsedUtcTicks => Interlocked.Read(ref this.lastUsedUtcTicks);

        public void Touch() => Interlocked.Exchange(
            ref this.lastUsedUtcTicks,
            DateTimeOffset.UtcNow.UtcTicks);
    }
}
