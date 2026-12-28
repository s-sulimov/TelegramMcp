namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>The position of a page in the search result.</summary>
/// <param name="Offset">The number of messages before the page.</param>
/// <param name="Returned">The number of messages on the page.</param>
/// <param name="NextCursor">The cursor of the next page, or <see langword="null"/> on the last page.</param>
internal sealed record SearchPagePosition(int Offset, int Returned, string? NextCursor = null);
