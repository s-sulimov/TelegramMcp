namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>An immutable search snapshot and its paging parameters.</summary>
/// <param name="SearchId">Search identifier.</param>
/// <param name="Messages">Ordered search matches.</param>
/// <param name="Warnings">Warnings collected during the search.</param>
/// <param name="Truncated">Whether the result limit was reached.</param>
/// <param name="Complete">Whether the search completed without omissions.</param>
/// <param name="PageSize">Maximum number of messages per page.</param>
/// <param name="MaxTextLength">Optional maximum length of message text.</param>
internal sealed record SearchResultSnapshot(
    string SearchId,
    IReadOnlyList<FoundMessage> Messages,
    IReadOnlyList<string> Warnings,
    bool Truncated,
    bool Complete,
    int PageSize,
    int? MaxTextLength);
