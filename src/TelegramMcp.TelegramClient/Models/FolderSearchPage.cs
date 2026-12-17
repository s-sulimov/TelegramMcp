namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>A page of folder search results.</summary>
/// <param name="SearchId">Identifier of the search.</param>
/// <param name="TotalFound">Total number of cached matches.</param>
/// <param name="Offset">Zero-based offset into the results.</param>
/// <param name="Messages">Messages on this page.</param>
/// <param name="Warnings">Search failures of individual chats.</param>
/// <param name="SkippedChats">Folder chats excluded from the search by its rules.</param>
/// <param name="Truncated">Whether the result limit was reached.</param>
/// <param name="Complete">Whether the search completed without omissions.</param>
/// <param name="MaxTextLength">Optional maximum length of message text.</param>
public sealed record FolderSearchPage(
    string SearchId,
    int TotalFound,
    int Offset,
    IReadOnlyList<FoundMessage> Messages,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> SkippedChats,
    bool Truncated,
    bool Complete,
    int? MaxTextLength = null);
