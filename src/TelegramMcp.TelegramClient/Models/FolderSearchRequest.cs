namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Parameters for a new folder message search.</summary>
public sealed record FolderSearchRequest(
    string FolderTitle,
    IReadOnlyList<string> Keywords,
    MatchMode MatchMode,
    DateTimeOffset From,
    DateTimeOffset To,
    int PageSize,
    int MaxMatches);
