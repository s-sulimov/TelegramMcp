namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Parameters for a new folder message search.</summary>
/// <param name="FolderTitle">Name of the Telegram folder.</param>
/// <param name="Keywords">Words or phrases to search for.</param>
/// <param name="MatchMode">How keywords are matched.</param>
/// <param name="From">Inclusive start of the search period.</param>
/// <param name="To">Inclusive end of the search period.</param>
/// <param name="PageSize">Maximum number of messages per page.</param>
/// <param name="MaxMatches">Maximum number of retained matches.</param>
/// <param name="MaxTextLength">Optional maximum length of message text.</param>
public sealed record FolderSearchRequest(
    string FolderTitle,
    IReadOnlyList<string> Keywords,
    MatchMode MatchMode,
    DateTimeOffset From,
    DateTimeOffset To,
    int PageSize,
    int MaxMatches,
    int? MaxTextLength = null);
