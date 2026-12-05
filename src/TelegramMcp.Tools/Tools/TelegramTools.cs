namespace Sulimov.TelegramMcp.Tools;

using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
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
    IFolderMessageSearchService searchService,
    ToolsOptions options,
    ILogger<TelegramTools> logger)
{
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
        Name = "search_folder_messages",
        Title = "Search Telegram folder messages",
        ReadOnly = true,
        Destructive = false,
        Idempotent = false,
        OpenWorld = true)]
    [Description("Searches messages in all chats of a Telegram folder by keywords within a period. Returns links to messages, their text and links contained in them. Media is not returned. Private dialogs and basic groups are skipped. Telegram server search is word-based; all-mode uses local substring checking.")]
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

            var size = pageSize ?? options.DefaultPageSize;
            List<string> validationErrors = ValidateArgumentsAndCreateRequest(
                folder, keywords, matchMode, from, to, size, maxTextLength, options.MaxMatches, out FolderSearchRequest? request);
            if (validationErrors.Count > 0)
            {
                return Error("InvalidArguments", string.Join("; ", validationErrors));
            }

            FolderSearchResult result = await searchService.SearchAsync(request!, cancellationToken);
            return this.ToToolResult(result);
        }
        catch (IOException exception) when (
            OperatingSystem.IsWindows() &&
            (exception.HResult & 0xFFFF) is 32 or 33)
        {
            LogTelegramSearchFailed(logger, exception);
            return Error("TelegramError", "TelegramError: the Telegram session file is in use. Stop other MCP or authorization processes and retry.");
        }
        catch (Exception exception) when (
            exception is IOException or SocketException or HttpRequestException or TimeoutException)
        {
            LogTelegramSearchFailed(logger, exception);
            return Error("TelegramError", "TelegramError: Telegram or network request failed.");
        }
    }

    /// <summary>Creates an MCP tool error response.</summary>
    /// <param name="code">Error code.</param>
    /// <param name="message">Error description.</param>
    /// <returns>The error response.</returns>
    internal static CallToolResult Error(string code, string message)
    {
        ErrorDto errorDto = new(code, message);
        var json = JsonSerializer.Serialize(errorDto, TelegramJsonOptions.Default);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = json }],
            StructuredContent = JsonSerializer.SerializeToElement(errorDto, TelegramJsonOptions.Default),
            IsError = true,
        };
    }

    /// <summary>Parses a UTC date in the required format.</summary>
    /// <param name="value">Date string to parse.</param>
    /// <param name="date">Parsed date when successful.</param>
    /// <returns>Whether parsing succeeded.</returns>
    internal static bool TryParseIso(string value, out DateTimeOffset date) =>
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

    private static CallToolResult Success(FolderSearchPage page)
    {
        var nextOffset = page.Offset + page.Messages.Count;
        var nextCursor = nextOffset < page.TotalFound
            ? $"{page.SearchId}:{nextOffset}"
            : null;

        SearchMessageDto[] messages =
        [
            .. page.Messages.Select(message =>
            {
                var text = message.Text;
                var truncated = page.MaxTextLength.HasValue && text.Length > page.MaxTextLength.Value;
                if (truncated)
                {
                    text = TruncateText(text.AsSpan(), page.MaxTextLength!.Value).ToString();
                }

                return new SearchMessageDto(
                    message.Link,
                    message.ChatTitle,
                    message.Date.ToUniversalTime().ToString(
                        "yyyy-MM-dd'T'HH:mm:ss'Z'",
                        CultureInfo.InvariantCulture),
                    text,
                    truncated,
                    message.Links);
            }),
        ];

        SearchResultDto resultDto = new(
            page.TotalFound,
            new PageDto(page.Offset, page.Messages.Count, nextCursor),
            messages,
            page.Warnings,
            page.Truncated,
            page.Complete);

        var json = JsonSerializer.Serialize(resultDto, TelegramJsonOptions.Default);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = json }],
            StructuredContent = JsonSerializer.SerializeToElement(resultDto, TelegramJsonOptions.Default),
            IsError = false,
        };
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

    private static ReadOnlySpan<char> TruncateText(ReadOnlySpan<char> text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        var index = length;
        while (index >= 0 && !char.IsWhiteSpace(text[index]))
        {
            index--;
        }

        if (index >= 0)
        {
            return text[..index].TrimEnd();
        }

        if (length > 0 && char.IsHighSurrogate(text[length - 1]) && char.IsLowSurrogate(text[length]))
        {
            length--;
        }

        return text[..length];
    }

    [LoggerMessage(
        EventName = "TelegramSearchFailed",
        Level = LogLevel.Warning,
        Message = "Telegram search failed.")]
    private static partial void LogTelegramSearchFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        EventName = "InvalidFolderSearchResult",
        Level = LogLevel.Error,
        Message = "Folder search returned an invalid result: status {Status}, page present {HasPage}.")]
    private static partial void LogInvalidFolderSearchResult(ILogger logger, FolderSearchStatus status, bool hasPage);

    private async Task<CallToolResult> GetCursorPageAsync(
        string cursor,
        CancellationToken cancellationToken)
    {
        if (!TryDecodeCursor(cursor, out var searchId, out var offset))
        {
            return Error("CursorExpired", "CursorExpired: the cursor is unknown or invalid. Repeat the search.");
        }

        FolderSearchResult result = await searchService.GetPageAsync(searchId, offset, cancellationToken);
        return this.ToToolResult(result);
    }

    private CallToolResult ToToolResult(FolderSearchResult result)
    {
        return result.Status switch
        {
            FolderSearchStatus.Success when result.Page is not null => Success(result.Page),
            FolderSearchStatus.NotAuthorized => Error("NotAuthorized", "NotAuthorized: first run TelegramMcp --auth ..."),
            FolderSearchStatus.FolderNotFound => Error(
                "FolderNotFound",
                $"FolderNotFound: folder was not found. Available folders: {(result.AvailableFolders.Count == 0 ? "none" : string.Join(", ", result.AvailableFolders))}"),
            FolderSearchStatus.CursorExpired => Error("CursorExpired", "CursorExpired: repeat the search because the cursor has expired."),
            FolderSearchStatus.InvalidConfiguration => Error("TelegramError", $"TelegramError: {result.Details}"),
            FolderSearchStatus.TelegramError => Error("TelegramError", "TelegramError: Telegram or network request failed."),
            _ => this.InvalidSearchResult(result),
        };
    }

    private CallToolResult InvalidSearchResult(FolderSearchResult result)
    {
        LogInvalidFolderSearchResult(logger, result.Status, result.Page is not null);
        return Error("InternalError", "InternalError: unable to process the search result.");
    }
}
