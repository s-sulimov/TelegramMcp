
using System.Text.Json.Serialization;

namespace Sulimov.TelegramMcp.Tools;
internal sealed record SearchMessageDto(
    [property: JsonPropertyName("link")] string Link,
    [property: JsonPropertyName("chat")] string Chat,
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("textTruncated")] bool TextTruncated,
    [property: JsonPropertyName("links")] IReadOnlyList<string> Links);
