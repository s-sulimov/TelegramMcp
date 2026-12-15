namespace Sulimov.TelegramMcp.TelegramClient;

using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using TL;
using WTelegram;

/// <summary>Default Telegram folder message search implementation.</summary>
public sealed partial class MessageSearchService : IMessageSearchService, IDisposable
{
    private const int TelegramSearchPageSize = 100;

    private readonly TelegramClientOptions options;
    private readonly ILogger<MessageSearchService> logger;
    private readonly string sessionPathName;
    private readonly SemaphoreSlim searchSemaphore;
    private readonly FolderSearchCache searchCache;
    private readonly Lock clientLock = new();
    private bool disposed;

    /// <summary>Initializes a new instance of the <see cref="MessageSearchService"/> class.</summary>
    /// <param name="options">Telegram client and search settings.</param>
    /// <param name="logger">Logger for Telegram search warnings and failures.</param>
    /// <param name="sessionPathName">Optional Telegram session file path.</param>
    public MessageSearchService(
        TelegramClientOptions options,
        ILogger<MessageSearchService> logger,
        string? sessionPathName = null)
    {
        this.options = options;
        this.logger = logger;
        this.sessionPathName = sessionPathName ??
            Path.Combine(AppContext.BaseDirectory, TelegramConstants.SessionFileName);
        this.searchSemaphore = new SemaphoreSlim(Math.Max(1, options.MaxParallelSearches));
        this.searchCache = new FolderSearchCache();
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
    public async Task<FolderSearchResult> SearchInFolderAsync(FolderSearchRequest request, CancellationToken cancellationToken)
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
        SearchResultSnapshot? cached = this.searchCache.Get(searchId);
        return Task.FromResult(cached is null
            ? FolderSearchResult.CursorExpired()
            : FolderSearchResult.Success(CreatePage(cached, offset)));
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

    private static async Task<(Messages_MessagesBase? Response, string? Warning)> SearchMessagesPageAsync(
        Client telegram,
        InputPeer peer,
        string query,
        FolderSearchRequest request,
        int offsetId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            Messages_MessagesBase response = await TL.SchemaExtensions.Messages_Search(
                client: telegram,
                peer: peer,
                q: query,
                filter: null,
                min_date: GetTelegramLowerDate(request.From),
                max_date: GetTelegramUpperDate(request.To),
                offset_id: offsetId,
                add_offset: 0,
                limit: TelegramSearchPageSize,
                max_id: 0,
                min_id: 0,
                hash: 0,
                from_id: null,
                top_msg_id: null,
                saved_peer_id: null,
                saved_reaction: []);
            return (response, null);
        }
        catch (Exception exception) when (
            exception is not RpcException { Code: 401 } and
                (RpcException or WTException or IOException or SocketException or HttpRequestException or TimeoutException))
        {
            return (null, $"Chat skipped: Telegram search failed ({GetSafeError(exception)}).");
        }
    }

    private static int GetNextOffset(Messages_MessagesBase response, int currentOffsetId)
    {
        var nextOffsetId = response.Messages
            .OfType<Message>()
            .Select(message => (int?)message.id)
            .Min();
        return nextOffsetId is null || (currentOffsetId != 0 && nextOffsetId >= currentOffsetId) ? 0 : nextOffsetId.Value;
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

    private static FolderSearchPage CreatePage(SearchResultSnapshot cached, int offset)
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

    private static (List<InputPeer> Peers, List<string> Warnings) GetPeers(DialogFilterBase folder)
    {
        IEnumerable<InputPeer> folderPeers = folder.IncludePeers
            .Concat(folder.PinnedPeers)
            .DistinctBy(peer => (peer.GetType(), peer.ID));
        return GetLinkSupportedPeers(folderPeers);
    }

    /// <summary>Selects peers with supported message links.</summary>
    /// <param name="peers">Peers to inspect.</param>
    /// <returns>The supported peers and a warning for each skipped peer.</returns>
    private static (List<InputPeer> Peers, List<string> Warnings) GetLinkSupportedPeers(IEnumerable<InputPeer> peers)
    {
        List<InputPeer> supportedPeers = [];
        List<string> warnings = [];
        foreach (InputPeer peer in peers)
        {
            if (IsLinkSupportedPeer(peer))
            {
                supportedPeers.Add(peer);
            }
            else
            {
                warnings.Add($"Chat {peer.GetType().Name} {peer.ID} skipped: no supported message link.");
            }
        }

        return (supportedPeers, warnings);
    }

    private static async Task<SearchResult> SearchKeywordAsync(
        Client telegram,
        InputPeer peer,
        string query,
        FolderSearchRequest request,
        CancellationToken cancellationToken)
    {
        List<FoundEntry> entries = [];
        List<string> warnings = [];
        var offsetId = 0;
        var queryMatchLimit = Math.Max(1, request.MaxMatches);
        var queryMatchCount = 0;
        HashSet<(long PeerId, int MessageId)> processedMessages = [];

        Messages_MessagesBase? response;
        do
        {
            (response, var warning) = await SearchMessagesPageAsync(
                telegram,
                peer,
                query,
                request,
                offsetId,
                cancellationToken);
            if (warning is not null)
            {
                warnings.Add(warning);
            }

            if (response is null)
            {
                return new SearchResult(entries, warnings);
            }

            foreach (Message message in response.Messages.OfType<Message>())
            {
                FoundMessage? foundMessage = CreateFoundMessage(response, peer, message, request, out (long PeerId, int MessageId) key);
                if (foundMessage is null || !processedMessages.Add(key))
                {
                    continue;
                }

                entries.Add(new FoundEntry(key.PeerId, key.MessageId, foundMessage));
                queryMatchCount++;
                if (queryMatchCount > queryMatchLimit)
                {
                    return new SearchResult(entries, warnings);
                }
            }

            offsetId = GetNextOffset(response, offsetId);
            if (offsetId == 0)
            {
                return new SearchResult(entries, warnings);
            }
        }
        while (response.Messages.Length >= TelegramSearchPageSize);

        return new SearchResult(entries, warnings);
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

        Client? telegram = this.Client;
        if (telegram is null)
        {
            return FolderSearchResult.NotAuthorized();
        }

        await telegram.ConnectAsync();
        Messages_DialogFilters requestResult = await telegram.Messages_GetDialogFilters();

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
        (List<InputPeer> peers, List<string> peerWarnings) = GetPeers(folder);
        (SearchResultBuilder searchResult, List<string> searchWarnings) = await this.SearchMessagesAsync(telegram, peers, request, cancellationToken);
        string[] warnings = [.. peerWarnings, .. searchWarnings];
        return this.CreateSearchResult(request, searchResult, warnings);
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

    private async Task<(SearchResultBuilder SearchResult, List<string> Warnings)> SearchMessagesAsync(
        Client telegram,
        List<InputPeer> peers,
        FolderSearchRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IEnumerable<Task<SearchResult>> tasks = peers.Select(peer => this.SearchPeerMessagesAsync(
            telegram,
            peer,
            request,
            cancellationToken));
        SearchResult[] rawResults = await Task.WhenAll(tasks);

        SearchResultBuilder searchResult = new(request.MaxMatches);
        List<string> warnings = [];
        foreach (SearchResult result in rawResults)
        {
            foreach (FoundEntry entry in result.Entries)
            {
                searchResult.TryAdd(entry.PeerId, entry.MessageId, entry.Message);
            }

            warnings.AddRange(result.Warnings);
        }

        return (searchResult, warnings);
    }

    private FolderSearchResult CreateSearchResult(
        FolderSearchRequest request,
        SearchResultBuilder searchResult,
        string[] warnings)
    {
        var complete = warnings.Length == 0 && !searchResult.Truncated;
        var searchId = Guid.NewGuid().ToString("N");
        SearchResultSnapshot snapshot = new(searchId, searchResult.GetOrdered(), warnings, searchResult.Truncated, complete, request.PageSize, request.MaxTextLength);
        this.searchCache.Store(snapshot);
        return FolderSearchResult.Success(CreatePage(snapshot, 0));
    }

    private async Task<SearchResult> SearchPeerMessagesAsync(
        Client telegram,
        InputPeer peer,
        FolderSearchRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await this.searchSemaphore.WaitAsync(cancellationToken);

        List<FoundEntry> entries = [];
        List<string> warnings = [];
        try
        {
            IReadOnlyList<string> queries = request.MatchMode == MatchMode.All
                ? [request.Keywords.OrderByDescending(k => k.Length).First()]
                : request.Keywords;
            foreach (var query in queries)
            {
                SearchResult queryResult = await SearchKeywordAsync(
                    telegram,
                    peer,
                    query,
                    request,
                    cancellationToken);
                entries.AddRange(queryResult.Entries);
                warnings.AddRange(queryResult.Warnings);
            }
        }
        catch (Exception ex)
        {
            var error = GetSafeError(ex);
            warnings.Add($"Chat {peer.GetType().Name} {peer.ID} skipped: Telegram search failed ({error}).");
        }
        finally
        {
            this.searchSemaphore.Release();
        }

        return new SearchResult(entries, warnings);
    }

    private readonly record struct FoundEntry(long PeerId, int MessageId, FoundMessage Message);

    private sealed record FolderDescriptor(string Title, DialogFilterBase Filter);

    private sealed record SearchResult(List<FoundEntry> Entries, List<string> Warnings);
}
