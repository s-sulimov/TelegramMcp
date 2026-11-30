
using System.Text.Json.Serialization;

namespace Sulimov.TelegramMcp.Tools;
internal sealed record PageDto(
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("returned")] int Returned,
    [property: JsonPropertyName("nextCursor")] string? NextCursor);
