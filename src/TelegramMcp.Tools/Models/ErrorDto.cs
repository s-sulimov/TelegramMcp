
using System.Text.Json.Serialization;

namespace Sulimov.TelegramMcp.Tools;
internal sealed record ErrorDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);
