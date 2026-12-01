namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

internal sealed record PageDto(
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("returned")] int Returned,
    [property: JsonPropertyName("nextCursor")] string? NextCursor);
