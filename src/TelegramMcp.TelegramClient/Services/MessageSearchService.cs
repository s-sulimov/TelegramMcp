namespace Sulimov.TelegramMcp.TelegramClient;

using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using TL;
using WTelegram;

/// <summary>Default Telegram folder message search implementation.</summary>
public sealed partial class MessageSearchService : IMessageSearchService
{
    private const int TelegramSearchPageSize = 100;

    private readonly ILogger<MessageSearchService> logger;
    private readonly ITelegramClientWrapper telegramClient;
    private readonly SemaphoreSlim searchSemaphore;
    private readonly FolderSearchCache searchCache;

    /// <summary>Initializes a new instance of the <see cref="MessageSearchService"/> class.</summary>
    /// <param name="options">Telegram client and search settings.</param>
    /// <param name="logger">Logger for Telegram search warnings and failures.</param>
    /// <param name="telegramClient">Telegram client wrapper used for all Telegram calls.</param>
    public MessageSearchService(
        TelegramClientOptions options,
        ILogger<MessageSearchService> logger,
        ITelegramClientWrapper telegramClient)
    {
        this.logger = logger;
        this.telegramClient = telegramClient;
        this.searchSemaphore = new SemaphoreSlim(Math.Max(1, options.MaxParallelSearches));
        this.searchCache = new FolderSearchCache();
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
            return FolderSearchResult.CreateNotAuthorized();
        }
        catch (Exception exception) when (exception is RpcException or WTException)
        {
            this.LogTelegramSearchFailed(GetSafeError(exception));
            return FolderSearchResult.CreateTelegramError();
        }
    }

    /// <inheritdoc/>
    public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SearchResultSnapshot? snapshot = this.searchCache.Get(searchId);
        if (snapshot is null)
        {
            return Task.FromResult(FolderSearchResult.CreateCursorExpired());
        }

        // The first page exists even if nothing was found.
        var isOutOfRange = offset > 0 && offset >= snapshot.Messages.Count;
        return Task.FromResult(isOutOfRange
            ? FolderSearchResult.CreateCursorOutOfRange()
            : FolderSearchResult.CreateSuccess(CreatePage(snapshot, offset)));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        this.searchSemaphore.Dispose();
        this.searchCache.Dispose();
    }

    /// <summary>Selects the newest unique messages up to the result limit.</summary>
    /// <param name="entries">Matches from all chats and queries, possibly with duplicates.</param>
    /// <param name="maxMatches">Maximum number of retained matches.</param>
    /// <returns>The retained messages, newest first, and whether older matches were dropped.</returns>
    private static (FoundMessage[] Messages, bool Truncated) SelectNewestMessages(
        IEnumerable<FoundEntry> entries,
        int maxMatches)
    {
        var matchLimit = Math.Max(1, maxMatches);
        FoundEntry[] uniqueEntries = [.. entries.DistinctBy(entry => (entry.PeerId, entry.MessageId))];
        FoundMessage[] newestMessages =
        [
            .. uniqueEntries
                .OrderByDescending(entry => entry.Message.Date)
                .ThenBy(entry => entry.Message.Link, StringComparer.Ordinal)
                .ThenBy(entry => entry.PeerId)
                .ThenBy(entry => entry.MessageId)
                .Take(matchLimit)
                .Select(entry => entry.Message),
        ];
        return (newestMessages, uniqueEntries.Length > matchLimit);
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

        Channel? channel = FindChannel(response, peer);
        if (channel is null)
        {
            return null;
        }

        var messageText = message.message ?? string.Empty;
        var webPageUrl = MessageLinkHelper.GetWebPageUrl(message.media);
        IReadOnlyList<string> extractedLinks = MessageLinkHelper.ExtractUrls(messageText, message.entities, webPageUrl);
        if (string.IsNullOrEmpty(messageText) && extractedLinks.Count == 0)
        {
            return null;
        }

        var link = MessageLinkHelper.BuildMessageLink(
            GetFirstUsername(channel),
            channel.id,
            message.id,
            GetTopicId(message));
        if (link is null)
        {
            return null;
        }

        key = (channel.id, message.id);
        return new FoundMessage(link, channel.title, dateOffset, messageText, extractedLinks);
    }

    private static bool IsLinkSupportedPeer(InputPeer peer) => peer is InputPeerChannel;

    private static async Task<(Messages_MessagesBase? Response, string? Warning)> SearchMessagesPageAsync(
        ITelegramClientWrapper telegram,
        InputPeer peer,
        string query,
        FolderSearchRequest request,
        int offsetId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            Messages_MessagesBase response = await telegram.SearchMessagesAsync(
                peer,
                query,
                GetTelegramLowerDate(request.From),
                GetTelegramUpperDate(request.To),
                offsetId,
                TelegramSearchPageSize);
            return (response, null);
        }
        catch (Exception exception) when (
            exception is not RpcException { Code: 401 } && (exception is RpcException or WTException || IsNetworkFailure(exception)))
        {
            return (null, CreateChatSearchFailedWarning(peer, exception));
        }
    }

    /// <summary>
    /// Checks whether a Telegram call failed because of the network. The calls do not receive the token of the search,
    /// so a canceled call means that the Telegram library lost the connection, not that the client stopped the search.
    /// </summary>
    /// <param name="exception">The exception thrown by the call.</param>
    /// <returns><see langword="true"/> if the network failed.</returns>
    private static bool IsNetworkFailure(Exception exception) =>
        exception is IOException or SocketException or HttpRequestException or TimeoutException or OperationCanceledException;

    private static int GetNextOffset(Messages_MessagesBase response, int currentOffsetId)
    {
        var nextOffsetId = response.Messages
            .OfType<Message>()
            .Select(message => (int?)message.id)
            .Min();
        return nextOffsetId is null || (currentOffsetId != 0 && nextOffsetId >= currentOffsetId) ? 0 : nextOffsetId.Value;
    }

    /// <summary>
    /// Checks whether a page already goes past the start of the search period. Messages come from newest to oldest,
    /// so the next pages would only have older ones. Without the check, a search in which Telegram ignores the lower date bound reads the whole chat.
    /// </summary>
    /// <param name="response">The loaded page.</param>
    /// <param name="from">Inclusive start of the search period.</param>
    /// <returns><see langword="true"/> if the page has a message older than the period.</returns>
    private static bool HasReachedPeriodStart(Messages_MessagesBase response, DateTimeOffset from) =>
        response.Messages.OfType<Message>().Any(message => message.date < from.UtcDateTime);

    private static bool MatchesAllKeywords(Message message, FolderSearchRequest request)
    {
        return request.MatchMode != MatchMode.All ||
               request.Keywords.All(keyword =>
                   (message.message ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static Channel? FindChannel(Messages_MessagesBase response, InputPeer peer)
    {
        if (peer is not InputPeerChannel channelPeer)
        {
            return null;
        }

        PeerChannel channel = new() { channel_id = channelPeer.channel_id };
        return response.UserOrChat(channel) as Channel;
    }

    private static int? GetTopicId(Message message) => message.reply_to switch
    {
        MessageReplyHeader header when !header.flags.HasFlag(MessageReplyHeader.Flags.forum_topic) => null,
        MessageReplyHeader { reply_to_top_id: > 0 } header => header.reply_to_top_id,
        MessageReplyHeader header => header.reply_to_msg_id,
        _ => null,
    };

    private static string? GetFirstUsername(Channel channel)
    {
        foreach (var username in channel.ActiveUsernames)
        {
            return username;
        }

        return channel.username;
    }

    private static string CreateChatSearchFailedWarning(InputPeer peer, Exception exception) =>
        $"Chat {peer.GetType().Name} {peer.ID} skipped: Telegram search failed ({GetSafeError(exception)}).";

    private static string GetSafeError(Exception exception)
    {
        return exception switch
        {
            RpcException { Code: 420 } => "flood wait",
            RpcException rpcException => rpcException.Message,
            _ => exception.GetType().Name,
        };
    }

    private static FolderSearchPage CreatePage(SearchResultSnapshot snapshot, int offset)
    {
        var safeOffset = Math.Max(0, offset);
        var safeSize = Math.Clamp(snapshot.PageSize, 1, 100);
        FoundMessage[] page = [.. snapshot.Messages.Skip(safeOffset).Take(safeSize)];
        return new FolderSearchPage(
            snapshot.SearchId,
            snapshot.Messages.Count,
            safeOffset,
            page,
            snapshot.Warnings,
            snapshot.SkippedChats,
            snapshot.Truncated,
            snapshot.Complete,
            snapshot.MaxTextLength);
    }

    private static (List<InputPeer> Peers, List<string> SkippedChats) GetPeers(DialogFilterBase folder)
    {
        IEnumerable<InputPeer> folderPeers = folder.IncludePeers
            .Concat(folder.PinnedPeers)
            .DistinctBy(peer => (peer.GetType(), peer.ID));
        return GetLinkSupportedPeers(folderPeers);
    }

    /// <summary>Selects peers with supported message links.</summary>
    /// <param name="peers">Peers to inspect.</param>
    /// <returns>The supported peers and the type and ID of each skipped peer.</returns>
    private static (List<InputPeer> Peers, List<string> SkippedChats) GetLinkSupportedPeers(IEnumerable<InputPeer> peers)
    {
        List<InputPeer> supportedPeers = [];
        List<string> skippedChats = [];
        foreach (InputPeer peer in peers)
        {
            if (IsLinkSupportedPeer(peer))
            {
                supportedPeers.Add(peer);
            }
            else
            {
                skippedChats.Add($"{peer.GetType().Name} {peer.ID}");
            }
        }

        return (supportedPeers, skippedChats);
    }

    private static async Task<SearchResult> SearchKeywordAsync(
        ITelegramClientWrapper telegram,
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
        while (response.Messages.Length >= TelegramSearchPageSize && !HasReachedPeriodStart(response, request.From));

        return new SearchResult(entries, warnings);
    }

    [LoggerMessage(
        EventName = "TelegramSearchFailed",
        Level = LogLevel.Warning,
        Message = "Telegram search failed ({Error}).")]
    private partial void LogTelegramSearchFailed(string error);

    [LoggerMessage(
        EventName = "SessionFileUnavailable",
        Level = LogLevel.Warning,
        Message = "The Telegram session file cannot be opened, most likely because another process uses it.")]
    private partial void LogSessionFileUnavailable(Exception exception);

    [LoggerMessage(
        EventName = "ChatSearchFailed",
        Level = LogLevel.Warning,
        Message = "{Warning}")]
    private partial void LogChatSearchFailed(string warning);

    [LoggerMessage(
        EventName = "MultipleFoldersFound",
        Level = LogLevel.Warning,
        Message = "Multiple Telegram folders have the name '{FolderName}'. Using the first one.")]
    private partial void LogMultipleFoldersFound(string folderName);

    private async Task<FolderSearchResult> SearchCoreAsync(FolderSearchRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        (TelegramSettingsError settingsError, var settingsErrorDescription) = this.telegramClient.ValidateSettings();
        if (settingsError == TelegramSettingsError.SessionNotFound)
        {
            return FolderSearchResult.CreateNotAuthorized();
        }

        if (settingsError == TelegramSettingsError.InvalidConfiguration)
        {
            return FolderSearchResult.CreateInvalidConfiguration(settingsErrorDescription ?? string.Empty);
        }

        try
        {
            if (!this.telegramClient.IsAuthorized())
            {
                return FolderSearchResult.CreateNotAuthorized();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The check opens the session file. The reason of the failure has different codes on different operating systems.
            this.LogSessionFileUnavailable(exception);
            return FolderSearchResult.CreateSessionUnavailable();
        }

        Messages_DialogFilters? requestResult = await this.TryGetFoldersAsync();
        if (requestResult is null)
        {
            return FolderSearchResult.CreateTelegramError();
        }

        DialogFilterBase[] tgFolders = [.. requestResult.filters.Where(f => f?.Title?.text?.Trim().Equals(request.FolderTitle.Trim(), StringComparison.OrdinalIgnoreCase) == true)];
        if (tgFolders.Length == 0)
        {
            IEnumerable<string> availableFolders = requestResult.filters
                .Select(f => f?.Title?.text)
                .OfType<string>()
                .Where(title => !string.IsNullOrWhiteSpace(title))
                .Distinct(StringComparer.Ordinal);
            return FolderSearchResult.CreateFolderNotFound([.. availableFolders]);
        }

        if (tgFolders.Length > 1)
        {
            this.LogMultipleFoldersFound(request.FolderTitle);
        }

        cancellationToken.ThrowIfCancellationRequested();
        DialogFilterBase folder = tgFolders.First();
        (List<InputPeer> peers, List<string> skippedChats) = GetPeers(folder);
        (List<FoundEntry> foundEntries, List<string> searchWarnings) = await this.SearchMessagesAsync(this.telegramClient, peers, request, cancellationToken);

        // Each failed chat has exactly one warning. An empty page would look like a search that found nothing.
        var isEveryChatFailed = peers.Count > 0 && searchWarnings.Count == peers.Count;
        return isEveryChatFailed && foundEntries.Count == 0
            ? FolderSearchResult.CreateTelegramError()
            : this.CreateSearchResult(request, foundEntries, searchWarnings, skippedChats);
    }

    /// <summary>Connects to Telegram and requests the folders.</summary>
    /// <returns>The folders, or <see langword="null"/> if the network failed.</returns>
    private async Task<Messages_DialogFilters?> TryGetFoldersAsync()
    {
        try
        {
            await this.telegramClient.ConnectAsync();
            return await this.telegramClient.GetDialogFiltersAsync();
        }
        catch (Exception exception) when (IsNetworkFailure(exception))
        {
            this.LogTelegramSearchFailed(GetSafeError(exception));
            return null;
        }
    }

    private async Task<(List<FoundEntry> Entries, List<string> Warnings)> SearchMessagesAsync(
        ITelegramClientWrapper telegram,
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

        List<FoundEntry> entries = [.. rawResults.SelectMany(peerResult => peerResult.Entries)];
        List<string> warnings = [.. rawResults.SelectMany(peerResult => peerResult.Warnings)];
        return (entries, warnings);
    }

    private FolderSearchResult CreateSearchResult(
        FolderSearchRequest request,
        List<FoundEntry> foundEntries,
        List<string> warnings,
        List<string> skippedChats)
    {
        (FoundMessage[] messages, var truncated) = SelectNewestMessages(foundEntries, request.MaxMatches);
        var complete = warnings.Count == 0 && !truncated;
        var searchId = Guid.NewGuid().ToString("N");
        SearchResultSnapshot snapshot = new(searchId, messages, warnings, skippedChats, truncated, complete, request.PageSize, request.MaxTextLength);
        this.searchCache.Store(snapshot);
        return FolderSearchResult.CreateSuccess(CreatePage(snapshot, 0));
    }

    private async Task<SearchResult> SearchPeerMessagesAsync(
        ITelegramClientWrapper telegram,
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
                if (warnings.Count > 0)
                {
                    // The other keywords would most likely fail too, and a flood wait would only get longer.
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not RpcException { Code: 401 })
        {
            warnings.Add(CreateChatSearchFailedWarning(peer, ex));
        }
        finally
        {
            this.searchSemaphore.Release();
        }

        foreach (var warning in warnings)
        {
            this.LogChatSearchFailed(warning);
        }

        return new SearchResult(entries, warnings);
    }

    private readonly record struct FoundEntry(long PeerId, int MessageId, FoundMessage Message);

    private sealed record SearchResult(List<FoundEntry> Entries, List<string> Warnings);
}
