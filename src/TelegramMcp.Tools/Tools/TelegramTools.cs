namespace Sulimov.TelegramMcp.Tools;

using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>MCP tools exposed by TelegramMcp.</summary>
[McpServerToolType]
public sealed partial class TelegramTools(
    IFolderMessageSearchService searchService,
    ToolsOptions options,
    ILogger<TelegramTools> logger)
{
    private static readonly string[] IsoDateFormats =
    [
        "yyyy-MM-dd",
        "yyyy-MM-dd'T'HH:mm",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd'T'HH:mm'Z'",
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mmzzz",
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"
    ];

    /// <summary>Searches messages in a Telegram folder.</summary>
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
        [Description("ISO 8601 period start")] string? from = null,
        [Description("ISO 8601 period end")] string? to = null,
        [Description("Page size from 1 to 100")] int? pageSize = null,
        [Description("Maximum text length")] int? maxTextLength = null,
        [Description("Opaque cursor from a previous response")] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var size = pageSize ?? options.DefaultPageSize;
            if (size is < 1 or > 100)
            {
                return Error("InvalidArguments", "pageSize must be from 1 to 100.");
            }

            if (maxTextLength is < 1)
            {
                return Error("InvalidArguments", "maxTextLength must be at least 1.");
            }

            if (!string.IsNullOrWhiteSpace(cursor))
            {
                return await GetCursorPageAsync(cursor, size, maxTextLength, cancellationToken);
            }

            if (string.IsNullOrWhiteSpace(folder))
            {
                return Error("InvalidArguments", "folder is required when cursor is not set.");
            }

            var cleanedKeywords = ValidateKeywords(keywords);
            if (cleanedKeywords is null)
            {
                return Error("InvalidArguments", "keywords must contain 1 to 10 non-empty words or phrases.");
            }

            var normalizedMode = string.IsNullOrWhiteSpace(matchMode) ? "any" : matchMode.Trim().ToLowerInvariant();
            if (normalizedMode is not ("any" or "all"))
            {
                return Error("InvalidArguments", "matchMode must be \"any\" or \"all\".");
            }

            if (string.IsNullOrWhiteSpace(from) || !TryParseIso(from, out DateTimeOffset fromDate))
            {
                return Error("InvalidArguments", "from must be a valid ISO 8601 date.");
            }

            DateTimeOffset toDate = DateTimeOffset.UtcNow;
            if (!string.IsNullOrWhiteSpace(to) && !TryParseIso(to, out toDate))
            {
                return Error("InvalidArguments", "to must be a valid ISO 8601 date.");
            }

            if (fromDate > toDate)
            {
                return Error("InvalidArguments", "from must not be later than to.");
            }

            FolderSearchRequest request = new(
                folder.Trim(),
                cleanedKeywords,
                normalizedMode == "all" ? MatchMode.All : MatchMode.Any,
                fromDate,
                toDate,
                size,
                options.MaxMatches);

            FolderSearchResult result = await searchService.SearchAsync(request, cancellationToken);
            return ToToolResult(result, maxTextLength);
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

    [LoggerMessage(
        EventName = "TelegramSearchFailed",
        Level = LogLevel.Warning,
        Message = "Telegram search failed.")]
    private static partial void LogTelegramSearchFailed(ILogger logger, Exception exception);

    private async Task<CallToolResult> GetCursorPageAsync(
        string cursor,
        int pageSize,
        int? maxTextLength,
        CancellationToken cancellationToken)
    {
        if (!CursorCodec.TryDecode(cursor, out var searchId, out var offset))
        {
            return Error("CursorExpired", "CursorExpired: the cursor is unknown or invalid. Repeat the search.");
        }

        FolderSearchResult result = await searchService.GetPageAsync(searchId, offset, pageSize, cancellationToken);
        return ToToolResult(result, maxTextLength);
    }

    private static CallToolResult ToToolResult(FolderSearchResult result, int? maxTextLength)
    {
        return result.Status switch
        {
            FolderSearchStatus.Success when result.Page is not null => Success(result.Page, maxTextLength),
            FolderSearchStatus.NotAuthorized => Error("NotAuthorized", "NotAuthorized: first run TelegramMcp --auth ..."),
            FolderSearchStatus.FolderNotFound => Error(
                "FolderNotFound",
                $"FolderNotFound: folder was not found. Available folders: {(result.AvailableFolders.Count == 0 ? "none" : string.Join(", ", result.AvailableFolders))}"),
            FolderSearchStatus.CursorExpired => Error("CursorExpired", "CursorExpired: repeat the search because the cursor has expired."),
            FolderSearchStatus.InvalidConfiguration => Error("TelegramError", $"TelegramError: {result.Details}"),
            FolderSearchStatus.TelegramError => Error("TelegramError", "TelegramError: Telegram or network request failed."),
            _ => throw new InvalidOperationException("Invalid folder search result.")
        };
    }

    private static CallToolResult Success(FolderSearchPage page, int? maxTextLength)
    {
        var nextOffset = page.Offset + page.Messages.Count;
        var nextCursor = nextOffset < page.TotalFound
            ? CursorCodec.Encode(page.SearchId, nextOffset)
            : null;

        SearchMessageDto[] messages = [.. page.Messages.Select(message =>
        {
            var text = message.Text;
            var truncated = maxTextLength.HasValue && text.Length > maxTextLength.Value;
            if (truncated)
            {
                text = TruncateUtf16(text, maxTextLength!.Value);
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
        })];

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
            IsError = false
        };
    }

    internal static CallToolResult Error(string code, string message)
    {
        ErrorDto errorDto = new(code, message);
        var json = JsonSerializer.Serialize(errorDto, TelegramJsonOptions.Default);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = json }],
            StructuredContent = JsonSerializer.SerializeToElement(errorDto, TelegramJsonOptions.Default),
            IsError = true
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

    internal static bool TryParseIso(string value, out DateTimeOffset date)
    {
        const string isoDatePattern =
            @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}(?:T[0-9]{2}:[0-9]{2}(?::[0-9]{2}(?:\.[0-9]{1,7})?)?(?:Z|[+-][0-9]{2}:[0-9]{2})?)?\z";
        if (Regex.IsMatch(value, isoDatePattern, RegexOptions.CultureInvariant) &&
            DateTimeOffset.TryParseExact(
                value,
                IsoDateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out date))
        {
            return true;
        }

        date = default;
        return false;
    }

    /// <summary>Truncates text without splitting an UTF-16 surrogate pair.</summary>
    internal static string TruncateUtf16(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        if (length > 0 && char.IsHighSurrogate(text[length - 1]) && char.IsLowSurrogate(text[length]))
        {
            length--;
        }

        return text[..length];
    }
}
