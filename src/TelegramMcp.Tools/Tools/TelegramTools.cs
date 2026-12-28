namespace Sulimov.TelegramMcp.Tools;

using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>MCP tools to interact with Telegram.</summary>
/// <param name="searchService">Service used to search Telegram folders.</param>
/// <param name="options">Tool configuration.</param>
/// <param name="logger">Logger for tool failures.</param>
[McpServerToolType]
public sealed partial class TelegramTools(
    IMessageSearchService searchService,
    ToolsOptions options,
    ILogger<TelegramTools> logger)
{
    /// <summary>The name of the search tool.</summary>
    internal const string SearchToolName = "search_folder_messages";

    private const string UtcDateFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>Searches messages in a Telegram folder.</summary>
    /// <param name="folder">Telegram folder name.</param>
    /// <param name="keywords">Words or phrases to search for.</param>
    /// <param name="matchMode">Keyword matching mode.</param>
    /// <param name="from">Start of the search period in UTC.</param>
    /// <param name="to">End of the search period in UTC.</param>
    /// <param name="pageSize">Maximum number of messages per page.</param>
    /// <param name="maxTextLength">Optional maximum length of message text.</param>
    /// <param name="cursor">Cursor for a subsequent page.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>The search page or an error response.</returns>
    [McpServerTool(
        Name = SearchToolName,
        Title = "Search Telegram folder messages",
        ReadOnly = true,
        Destructive = false,
        Idempotent = false,
        OpenWorld = true)]
    [Description("Searches messages in explicitly added or pinned chats of a Telegram folder by keywords within a period. Chats included only by folder rules are not searched. Returns links to messages, their text and links contained in them. Media is not returned. Private dialogs and basic groups are not searched and are listed in skippedChats. Chats whose search failed are listed in warnings. complete is true only if every searched chat succeeded and the result was not truncated by the match limit; skipped chats do not affect it. Telegram server search is word-based; all-mode uses local substring checking.")]
    public async Task<CallToolResult> SearchFolderMessagesAsync(
        [Description("Telegram folder name")] string? folder = null,
        [Description("One to ten keywords or phrases")] string[]? keywords = null,
        [Description("\"any\" or \"all\"")] string? matchMode = null,
        [Description("Period start in UTC, exactly yyyy-MM-ddTHH:mm:ssZ (e.g. 2026-12-02T18:30:00Z)")] string? from = null,
        [Description("Period end in UTC, exactly yyyy-MM-ddTHH:mm:ssZ (e.g. 2026-12-02T18:30:00Z); defaults to now")] string? to = null,
        [Description("Page size from 1 to 100; fixed for all pages of a search")] int? pageSize = null,
        [Description("Maximum text length in UTF-16 units; truncates at the nearest preceding whitespace when possible; fixed for all pages")] int? maxTextLength = null,
        [Description("Opaque cursor from a previous response; other arguments are ignored")] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                return await this.GetCursorPageAsync(cursor, cancellationToken);
            }

            var effectivePageSize = pageSize ?? options.DefaultPageSize;
            List<string> validationErrors = ValidateArgumentsAndCreateRequest(
                folder, keywords, matchMode, from, to, effectivePageSize, maxTextLength, options.MaxMatches, out FolderSearchRequest? request);
            if (validationErrors.Count > 0)
            {
                return new CallToolResult().WithError("InvalidArguments", string.Join("; ", validationErrors));
            }

            FolderSearchResult result = await searchService.SearchInFolderAsync(request!, cancellationToken);
            return result.ToToolResult(logger);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogTelegramSearchCanceled(logger);
            throw;
        }
        catch (Exception exception)
        {
            LogTelegramSearchFailed(logger, exception);
            return new CallToolResult().WithError("TelegramError", "TelegramError: search failed.");
        }
    }

    private static bool TryParseIso(string value, out DateTimeOffset date) =>
        DateTimeOffset.TryParseExact(
            value,
            UtcDateFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out date);

    private static List<string> ValidateArgumentsAndCreateRequest(
        string? folder,
        string[]? keywords,
        string? matchMode,
        string? from,
        string? to,
        int pageSize,
        int? maxTextLength,
        int maxMatches,
        out FolderSearchRequest? request)
    {
        request = null;
        List<string> errors = [];
        if (pageSize is < 1 or > 100)
        {
            errors.Add("pageSize must be from 1 to 100.");
        }

        if (maxTextLength is < 1)
        {
            errors.Add("maxTextLength must be at least 1.");
        }

        if (string.IsNullOrWhiteSpace(folder))
        {
            errors.Add("folder is required when cursor is not set.");
        }

        var cleanedKeywords = ValidateKeywords(keywords);
        if (cleanedKeywords is null)
        {
            errors.Add("keywords must contain 1 to 10 non-empty words or phrases.");
        }

        var normalizedMode = string.IsNullOrWhiteSpace(matchMode) ? "any" : matchMode.Trim().ToLowerInvariant();
        if (normalizedMode is not ("any" or "all"))
        {
            errors.Add("matchMode must be \"any\" or \"all\".");
        }

        DateTimeOffset fromDate = default;
        var validFrom = !string.IsNullOrWhiteSpace(from) && TryParseIso(from, out fromDate);
        if (!validFrom)
        {
            errors.Add("from must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.");
        }

        DateTimeOffset toDate = DateTimeOffset.UtcNow;
        var validTo = string.IsNullOrWhiteSpace(to) || TryParseIso(to, out toDate);
        if (!validTo)
        {
            errors.Add("to must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.");
        }

        if (validFrom && validTo && fromDate > toDate)
        {
            errors.Add("from must not be later than to.");
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        request = new FolderSearchRequest(
            folder!.Trim(),
            cleanedKeywords!,
            normalizedMode == "all" ? MatchMode.All : MatchMode.Any,
            fromDate,
            toDate,
            pageSize,
            maxMatches,
            maxTextLength);
        return errors;
    }

    private static bool TryDecodeCursor(string cursor, out string searchId, out int offset)
    {
        searchId = string.Empty;
        offset = 0;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        var separator = cursor.LastIndexOf(':');
        if (separator <= 0 || !int.TryParse(cursor.AsSpan(separator + 1), out var parsedOffset) || parsedOffset < 0)
        {
            return false;
        }

        searchId = cursor[..separator];
        offset = parsedOffset;
        return true;
    }

    private static string[]? ValidateKeywords(string[]? keywords)
    {
        if (keywords is null || keywords.Length is < 1 or > 10)
        {
            return null;
        }

        var cleaned = keywords.Select(k => k?.Trim()).Where(k => !string.IsNullOrEmpty(k)).Cast<string>().ToArray();
        return cleaned.Length == keywords.Length ? cleaned : null;
    }

    [LoggerMessage(
        EventName = "TelegramSearchFailed",
        Level = LogLevel.Warning,
        Message = "Telegram search failed.")]
    private static partial void LogTelegramSearchFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        EventName = "TelegramSearchCanceled",
        Level = LogLevel.Information,
        Message = "Telegram search was canceled.")]
    private static partial void LogTelegramSearchCanceled(ILogger logger);

    private async Task<CallToolResult> GetCursorPageAsync(
        string cursor,
        CancellationToken cancellationToken)
    {
        if (!TryDecodeCursor(cursor, out var searchId, out var offset))
        {
            return new CallToolResult().WithError("CursorExpired", "CursorExpired: the cursor is unknown or invalid. Repeat the search.");
        }

        FolderSearchResult result = await searchService.GetPageAsync(searchId, offset, cancellationToken);
        return result.ToToolResult(logger);
    }
}
