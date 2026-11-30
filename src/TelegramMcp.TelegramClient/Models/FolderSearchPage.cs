namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>A page of folder search results.</summary>
public sealed record FolderSearchPage(
    string SearchId,
    int TotalFound,
    int Offset,
    IReadOnlyList<FoundMessage> Messages,
    IReadOnlyList<string> Warnings,
    bool Truncated,
    bool Complete);
