namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

internal sealed record ErrorDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);
