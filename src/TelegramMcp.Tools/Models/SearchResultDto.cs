namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

/// <summary>A search response returned by the tool.</summary>
/// <param name="TotalFound">Total number of cached matches.</param>
/// <param name="Page">Pagination metadata.</param>
/// <param name="Messages">Messages on the current page.</param>
/// <param name="Warnings">Search failures of individual chats.</param>
/// <param name="SkippedChats">Folder chats excluded from the search by its rules.</param>
/// <param name="Truncated">Whether the result limit was reached.</param>
/// <param name="Complete">Whether the search completed without omissions.</param>
internal sealed record SearchResultDto(
    [property: JsonPropertyName("totalFound")] int TotalFound,
    [property: JsonPropertyName("page")] PageDto Page,
    [property: JsonPropertyName("messages")] IReadOnlyList<SearchMessageDto> Messages,
    [property: JsonPropertyName("warnings")] IReadOnlyList<string> Warnings,
    [property: JsonPropertyName("skippedChats")] IReadOnlyList<string> SkippedChats,
    [property: JsonPropertyName("truncated")] bool Truncated,
    [property: JsonPropertyName("complete")] bool Complete);
