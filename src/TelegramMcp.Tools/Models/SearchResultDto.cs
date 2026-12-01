namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

internal sealed record SearchResultDto(
    [property: JsonPropertyName("totalFound")] int TotalFound,
    [property: JsonPropertyName("page")] PageDto Page,
    [property: JsonPropertyName("messages")] IReadOnlyList<SearchMessageDto> Messages,
    [property: JsonPropertyName("warnings")] IReadOnlyList<string> Warnings,
    [property: JsonPropertyName("truncated")] bool Truncated,
    [property: JsonPropertyName("complete")] bool Complete);
