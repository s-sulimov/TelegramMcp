namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

/// <summary>Pagination metadata.</summary>
/// <param name="Offset">Offset of the first returned message.</param>
/// <param name="Returned">Number of returned messages.</param>
/// <param name="NextCursor">Cursor for the next page, if available.</param>
internal sealed record PageDto(
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("returned")] int Returned,
    [property: JsonPropertyName("nextCursor")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? NextCursor);
