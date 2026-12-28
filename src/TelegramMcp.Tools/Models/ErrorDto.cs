namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

/// <summary>An MCP tool error.</summary>
/// <param name="Code">Error code.</param>
/// <param name="Message">Error description.</param>
internal sealed record ErrorDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);
