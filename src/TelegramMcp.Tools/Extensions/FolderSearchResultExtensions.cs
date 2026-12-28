namespace Sulimov.TelegramMcp.Tools;

using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>Maps folder search results to MCP tool responses.</summary>
internal static partial class FolderSearchResultExtensions
{
    /// <summary>Converts a folder search result to its MCP tool response.</summary>
    /// <param name="result">Search result to map.</param>
    /// <param name="logger">Logger for malformed search results.</param>
    /// <returns>The corresponding MCP tool response.</returns>
    internal static CallToolResult ToToolResult(this FolderSearchResult result, ILogger logger) =>
        result.Status switch
        {
            FolderSearchStatus.Success when result.Page is not null => new CallToolResult().WithSearchPage(result.Page),
            FolderSearchStatus.NotAuthorized => new CallToolResult().WithError("NotAuthorized", "NotAuthorized: first run TelegramMcp --auth ..."),
            FolderSearchStatus.SessionUnavailable => new CallToolResult().WithError(
                "SessionUnavailable",
                "SessionUnavailable: the Telegram session file cannot be opened, most likely because another process uses it. Stop other TelegramMcp processes and repeat the search."),
            FolderSearchStatus.FolderNotFound => new CallToolResult().WithError(
                "FolderNotFound",
                $"FolderNotFound: folder was not found. Available folders: {(result.AvailableFolders.Count == 0 ? "none" : string.Join(", ", result.AvailableFolders))}"),
            FolderSearchStatus.CursorExpired => new CallToolResult().WithError("CursorExpired", "CursorExpired: repeat the search because the cursor has expired."),
            FolderSearchStatus.CursorOutOfRange => new CallToolResult().WithError(
                "CursorExpired",
                "CursorExpired: the cursor points past the end of the search results. Use nextCursor of the previous response or repeat the search."),
            FolderSearchStatus.InvalidConfiguration => new CallToolResult().WithError("TelegramError", $"TelegramError: {result.Details}"),
            FolderSearchStatus.TelegramError => new CallToolResult().WithError("TelegramError", "TelegramError: Telegram or network request failed."),
            _ => CreateInvalidResult(result, logger),
        };

    private static CallToolResult CreateInvalidResult(FolderSearchResult result, ILogger logger)
    {
        LogInvalidFolderSearchResult(logger, result.Status, result.Page is not null);
        return new CallToolResult().WithError("InternalError", "InternalError: unable to process the search result.");
    }

    [LoggerMessage(
        EventName = "InvalidFolderSearchResult",
        Level = LogLevel.Error,
        Message = "Folder search returned an invalid result: status {Status}, page present {HasPage}.")]
    private static partial void LogInvalidFolderSearchResult(ILogger logger, FolderSearchStatus status, bool hasPage);
}
