namespace Sulimov.TelegramMcp.TelegramClient;

using System.Collections.Concurrent;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using TL;
using WTelegram;

/// <summary>Default Telegram folder message search implementation.</summary>
public sealed partial class FolderMessageSearchService : IFolderMessageSearchService, IDisposable
{
    private const int SearchCacheCapacity = 20;
    private static readonly TimeSpan SearchCacheTtl = TimeSpan.FromMinutes(15);

    private readonly TelegramClientOptions options;
    private readonly ILogger<FolderMessageSearchService> logger;
    private readonly string sessionPathName;
    private readonly SemaphoreSlim searchSemaphore;
    private readonly ConcurrentDictionary<string, CachedSearch> searches = new();
    private readonly Lock clientLock = new();
    private readonly Lock cacheLock = new();
    private bool disposed;

    /// <summary>Initializes a new instance of the <see cref="FolderMessageSearchService"/> class.</summary>
    /// <param name="options">Telegram client and search settings.</param>
    /// <param name="logger">Logger for Telegram search warnings and failures.</param>
    /// <param name="sessionPathName">Optional Telegram session file path.</param>
    public FolderMessageSearchService(
        TelegramClientOptions options,
        ILogger<FolderMessageSearchService> logger,
        string? sessionPathName = null)
    {
        this.options = options;
        this.logger = logger;
        this.sessionPathName = sessionPathName ??
            Path.Combine(AppContext.BaseDirectory, TelegramConstants.SessionFileName);
        this.searchSemaphore = new SemaphoreSlim(Math.Max(1, options.MaxParallelSearches));
    }

    private Client? Client
    {
        get
        {
            lock (this.clientLock)
            {
                if (field is not null || this.disposed)
                {
                    return field;
                }

                Client telegram = new(this.ConfigureClient);
                if (telegram.UserId == 0)
                {
                    telegram.Dispose();
                    return null;
                }

                return field = telegram;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await this.SearchCoreAsync(request, cancellationToken);
        }
        catch (RpcException exception) when (exception.Code == 401)
        {
            return FolderSearchResult.NotAuthorized();
        }
        catch (Exception exception) when (exception is RpcException or WTException)
        {
            this.LogTelegramSearchFailed(GetSafeError(exception));
            return FolderSearchResult.TelegramError();
        }
    }

    /// <inheritdoc/>
    public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.EvictExpired();
        if (!this.searches.TryGetValue(searchId, out CachedSearch? cached))
        {
            return Task.FromResult(FolderSearchResult.CursorExpired());
        }

        cached.Touch();
        return Task.FromResult(FolderSearchResult.Success(CreatePage(cached, offset)));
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

    private static string? GetPeerName(Messages_PeerDialogs dialogs, long currentUserId, InputPeer peer)
    {
        if (peer is InputPeerUser or InputPeerUserFromMessage or InputPeerSelf)
        {
            var userId = peer is InputPeerSelf ? currentUserId : peer.ID;
            if (dialogs.users.TryGetValue(userId, out User? user))
            {
                var name = $"{user.first_name} {user.last_name}".Trim();
                return string.IsNullOrWhiteSpace(name) ? null : name;
            }
        }
        else if (peer is InputPeerChat or InputPeerChannelFromMessage &&
                 dialogs.chats.TryGetValue(peer.ID, out ChatBase? chat))
        {
            return string.IsNullOrWhiteSpace(chat.Title) ? null : chat.Title;
        }

        return null;
    }

    /// <summary>Calculates the lower date bound for a Telegram query.</summary>
    /// <param name="from">Inclusive start of the search period.</param>
    /// <returns>The Telegram lower bound.</returns>
    private static DateTime GetTelegramLowerDate(DateTimeOffset from)
    {
        DateTime utcFrom = from.UtcDateTime;
        return utcFrom > DateTime.UnixEpoch
            ? utcFrom.AddSeconds(-1)
            : DateTime.UnixEpoch;
    }

    /// <summary>Calculates the upper date bound for a Telegram query.</summary>
    /// <param name="to">Inclusive end of the search period.</param>
    /// <returns>The Telegram upper bound.</returns>
    private static DateTime GetTelegramUpperDate(DateTimeOffset to)
    {
        DateTime utcTo = to.UtcDateTime;
        DateTime maxSafeDate = DateTime.MaxValue.AddSeconds(-1);
        return utcTo < maxSafeDate
            ? utcTo.AddSeconds(1)
            : DateTime.MaxValue;
    }

    /// <summary>Creates a search result for a matching message with a supported link.</summary>
    /// <param name="response">Telegram response containing chat metadata.</param>
    /// <param name="peer">Peer containing the message.</param>
    /// <param name="message">Message to inspect.</param>
    /// <param name="request">Search parameters.</param>
    /// <param name="key">Message key used for deduplication.</param>
    /// <returns>The matching message, or <see langword="null"/> if it is excluded.</returns>
    private static FoundMessage? CreateFoundMessage(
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

        var text = message.message ?? string.Empty;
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

    private static bool IsLinkSupportedPeer(InputPeer peer) => peer is InputPeerChannel;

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

    private static bool MatchesAllKeywords(Message message, FolderSearchRequest request)
    {
        return request.MatchMode != MatchMode.All ||
               request.Keywords.All(keyword =>
                   (message.message ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static Channel? FindChat(Messages_MessagesBase response, InputPeer peer)
    {
        return peer is InputPeerChannel channelPeer
            ? response.UserOrChat(new PeerChannel { channel_id = channelPeer.channel_id }) as Channel
            : null;
    }

    private static string? GetWebPageUrl(MessageMedia? media) =>
        media is MessageMediaWebPage webPageMedia && webPageMedia.webpage is WebPage page ? page.url : null;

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

    private static FolderSearchPage CreatePage(CachedSearch cached, int offset)
    {
        var safeOffset = Math.Max(0, offset);
        var safeSize = Math.Clamp(cached.PageSize, 1, 100);
        FoundMessage[] page = [.. cached.Messages.Skip(safeOffset).Take(safeSize)];
        return new FolderSearchPage(
            cached.SearchId,
            cached.Messages.Count,
            safeOffset,
            page,
            cached.Warnings,
            cached.Truncated,
            cached.Complete,
            cached.MaxTextLength);
    }

    [LoggerMessage(
        EventName = "TelegramSearchFailed",
        Level = LogLevel.Warning,
        Message = "Telegram search failed ({Error}).")]
    private partial void LogTelegramSearchFailed(string error);

    [LoggerMessage(
        EventName = "MultipleFoldersFound",
        Level = LogLevel.Warning,
        Message = "Multiple Telegram folders have the name '{FolderName}'. Using the first one.")]
    private partial void LogMultipleFoldersFound(string folderName);

    private string? ConfigureClient(string requestedValue)
    {
        return requestedValue switch
        {
            TelegramConstants.ApiIdKey => this.options.ApiId,
            TelegramConstants.ApiHashKey => this.options.ApiHash.Trim(),
            TelegramConstants.PhoneNumberKey => this.options.PhoneNumber,
            TelegramConstants.SessionPathNameKey => this.sessionPathName,
            TelegramConstants.VerificationCodeKey or
                TelegramConstants.EmailVerificationCodeKey or
                TelegramConstants.PasswordKey => string.Empty,
            _ => null,
        };
    }

    private async Task<FolderSearchResult> SearchCoreAsync(FolderSearchRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FolderSearchResult? error = this.ValidateClientSettings();
        if (error is not null)
        {
            return error;
        }

        if (this.Client is null)
        {
            return FolderSearchResult.NotAuthorized();
        }

        await this.Client.ConnectAsync();
        Messages_DialogFilters requestResult = await this.Client.Messages_GetDialogFilters();

        DialogFilterBase[] tgFolders = [.. requestResult.filters.Where(f => f?.Title?.text?.Trim().Equals(request.FolderTitle.Trim(), StringComparison.OrdinalIgnoreCase) == true)];
        if (tgFolders.Length == 0)
        {
            return FolderSearchResult.FolderNotFound([.. requestResult.filters.Select(f => f?.Title?.text ?? string.Empty).Distinct(StringComparer.Ordinal)]);
        }

        if (tgFolders.Length > 1)
        {
            this.LogMultipleFoldersFound(request.FolderTitle);
        }

        cancellationToken.ThrowIfCancellationRequested();
        DialogFilterBase folder = tgFolders.First();
        (List<InputPeer> peers, var peerWarnings) = await this.GetPeersAsync(folder, cancellationToken);
        (SearchResultAccumulator found, var searchWarnings) = await this.SearchMessagesAsync(peers, request, cancellationToken);
        string[] warnings = [.. peerWarnings, .. searchWarnings];
        return this.CreateSearchResult(request, found, warnings);
    }

    private FolderSearchResult? ValidateClientSettings()
    {
        var apiIdValid = int.TryParse(this.options.ApiId, out var apiId) && apiId > 0;
        return (File.Exists(this.sessionPathName), apiIdValid, TelegramApiHashHelper.Normalize(this.options.ApiHash)) switch
        {
            (false, _, _) => FolderSearchResult.NotAuthorized(),
            (_, false, _) => FolderSearchResult.InvalidConfiguration("Telegram ApiId must be a positive number."),
            (_, _, null) => FolderSearchResult.InvalidConfiguration("Telegram ApiHash must contain exactly 32 hexadecimal characters."),
            _ => null,
        };
    }

    private async Task<(List<InputPeer> Peers, string[] Warnings)> GetPeersAsync(
        DialogFilterBase folder,
        CancellationToken cancellationToken)
    {
        ConcurrentQueue<string> warnings = new();
        List<InputPeer> peers =
        [
            .. folder.IncludePeers
                .Concat(folder.PinnedPeers)
                .DistinctBy(peer => (peer.GetType(), peer.ID)),
        ];
        await this.RemoveLinkUnsupportedPeersAsync(peers, warnings, cancellationToken);
        return (peers, [.. warnings]);
    }

    private async Task<(SearchResultAccumulator Found, string[] Warnings)> SearchMessagesAsync(
        List<InputPeer> peers,
        FolderSearchRequest request,
        CancellationToken cancellationToken)
    {
        ConcurrentQueue<string> warnings = new();
        SearchResultAccumulator found = new(request.MaxMatches);
        IEnumerable<Task> tasks = peers.Select(peer => this.SearchPeerAsync(
            peer,
            request,
            found,
            warnings,
            cancellationToken));
        await Task.WhenAll(tasks);
        return (found, [.. warnings]);
    }

    private FolderSearchResult CreateSearchResult(
        FolderSearchRequest request,
        SearchResultAccumulator found,
        string[] warnings)
    {
        var complete = warnings.Length == 0 && !found.Truncated;
        var searchId = Guid.NewGuid().ToString("N");
        CachedSearch cached = new(searchId, found.GetOrdered(), warnings, found.Truncated, complete, request.PageSize, request.MaxTextLength);
        this.Store(searchId, cached);
        return FolderSearchResult.Success(CreatePage(cached, 0));
    }

    private async Task RemoveLinkUnsupportedPeersAsync(
        List<InputPeer> peers,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        var supportedCount = 0;
        List<InputPeer> unsupportedPeers = [];
        for (var index = 0; index < peers.Count; index++)
        {
            InputPeer peer = peers[index];
            if (IsLinkSupportedPeer(peer))
            {
                peers[supportedCount++] = peer;
            }
            else
            {
                unsupportedPeers.Add(peer);
            }
        }

        peers.RemoveRange(supportedCount, peers.Count - supportedCount);
        if (unsupportedPeers.Count == 0)
        {
            return;
        }

        await this.AddUnsupportedPeerWarningsAsync(unsupportedPeers, warnings, cancellationToken);
    }

    private async Task AddUnsupportedPeerWarningsAsync(
        List<InputPeer> unsupportedPeers,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Client telegram = this.Client ?? throw new InvalidOperationException("Telegram client is not initialized.");
        Messages_PeerDialogs dialogs;
        try
        {
            InputDialogPeerBase[] dialogPeers = [.. unsupportedPeers.Select(peer => new InputDialogPeer { peer = peer })];
            dialogs = await telegram.Messages_GetPeerDialogs(dialogPeers);
        }
        catch (Exception exception) when (
            exception is not RpcException { Code: 401 } and
                (RpcException or WTException or IOException or SocketException or HttpRequestException or TimeoutException))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var error = GetSafeError(exception);
            foreach (InputPeer peer in unsupportedPeers)
            {
                warnings.Enqueue($"Chat {peer.GetType().Name} {peer.ID} skipped: no supported message link; name lookup failed ({error}).");
            }

            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (InputPeer peer in unsupportedPeers)
        {
            var name = GetPeerName(dialogs, telegram.UserId, peer);
            warnings.Enqueue(name is null
                ? $"Chat {peer.GetType().Name} {peer.ID} skipped: no supported message link; Telegram did not return its name."
                : $"Chat '{name}' skipped: no supported message link.");
        }
    }

    private async Task SearchPeerAsync(
        InputPeer peer,
        FolderSearchRequest request,
        SearchResultAccumulator found,
        ConcurrentQueue<string> warnings,
        CancellationToken cancellationToken)
    {
        await this.searchSemaphore.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<string> queries = request.MatchMode == MatchMode.All
                ? [request.Keywords.OrderByDescending(k => k.Length).First()]
                : request.Keywords;
            foreach (var query in queries)
            {
                await this.SearchQueryAsync(
                    peer,
                    query,
                    request,
                    found,
                    warnings,
                    cancellationToken);
            }
        }
        catch (Exception ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var error = GetSafeError(ex);
            warnings.Enqueue($"Chat {peer.GetType().Name} {peer.ID} skipped: Telegram search failed ({error}).");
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
            if (response is null)
            {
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
            if (offsetId == 0)
            {
                return;
            }
        }
    }

    private void EvictOldestSearches()
    {
        while (this.searches.Count >= Math.Max(1, SearchCacheCapacity))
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
        DateTimeOffset cutoff = DateTimeOffset.UtcNow - SearchCacheTtl;
        foreach (KeyValuePair<string, CachedSearch> pair in this.searches)
        {
            if (pair.Value.LastUsedUtcTicks < cutoff.UtcTicks)
            {
                this.searches.TryRemove(pair.Key, out _);
            }
        }
    }

    private void Store(string searchId, CachedSearch cached)
    {
        lock (this.cacheLock)
        {
            this.EvictExpired();
            this.EvictOldestSearches();
            this.searches[searchId] = cached;
        }
    }

    /// <summary>A cached search snapshot and its paging parameters.</summary>
    private sealed class CachedSearch
    {
        private long lastUsedUtcTicks;

        /// <summary>Initializes a new instance of the <see cref="CachedSearch"/> class.</summary>
        /// <param name="searchId">Identifier of the search.</param>
        /// <param name="messages">Ordered search matches.</param>
        /// <param name="warnings">Warnings collected during the search.</param>
        /// <param name="truncated">Whether the result limit was reached.</param>
        /// <param name="complete">Whether the search completed without omissions.</param>
        /// <param name="pageSize">Maximum number of messages per page.</param>
        /// <param name="maxTextLength">Optional maximum length of message text.</param>
        public CachedSearch(string searchId, IReadOnlyList<FoundMessage> messages, IReadOnlyList<string> warnings, bool truncated, bool complete, int pageSize, int? maxTextLength)
        {
            this.SearchId = searchId;
            this.Messages = messages;
            this.Warnings = warnings;
            this.Truncated = truncated;
            this.Complete = complete;
            this.PageSize = pageSize;
            this.MaxTextLength = maxTextLength;
            this.lastUsedUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        }

        /// <summary>Gets the search identifier.</summary>
        public string SearchId { get; }

        /// <summary>Gets the ordered matches.</summary>
        public IReadOnlyList<FoundMessage> Messages { get; }

        /// <summary>Gets the search warnings.</summary>
        public IReadOnlyList<string> Warnings { get; }

        /// <summary>Gets a value indicating whether the result limit was reached.</summary>
        public bool Truncated { get; }

        /// <summary>Gets a value indicating whether the search completed without omissions.</summary>
        public bool Complete { get; }

        /// <summary>Gets the page size.</summary>
        public int PageSize { get; }

        /// <summary>Gets the optional maximum length of message text.</summary>
        public int? MaxTextLength { get; }

        /// <summary>Gets the UTC ticks of the most recent access.</summary>
        public long LastUsedUtcTicks => Interlocked.Read(ref this.lastUsedUtcTicks);

        /// <summary>Updates the most recent access time.</summary>
        public void Touch() => Interlocked.Exchange(
            ref this.lastUsedUtcTicks,
            DateTimeOffset.UtcNow.UtcTicks);
    }

    private sealed record FolderDescriptor(string Title, DialogFilterBase Filter);
}
