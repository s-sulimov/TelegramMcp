namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>A finished search kept in the history.</summary>
/// <param name="SearchId">Search identifier.</param>
/// <param name="FolderTitle">Name of the searched Telegram folder.</param>
/// <param name="StartedAt">Time of the search in UTC.</param>
/// <param name="Messages">Exported messages.</param>
public sealed record SearchHistoryEntry(
    string SearchId,
    string FolderTitle,
    DateTime StartedAt,
    IReadOnlyList<FoundMessage> Messages);
