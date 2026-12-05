namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json.Serialization;

/// <summary>A message returned by the search tool.</summary>
/// <param name="Link">Message link.</param>
/// <param name="Chat">Chat title.</param>
/// <param name="Date">UTC message timestamp.</param>
/// <param name="Text">Message text, potentially shortened.</param>
/// <param name="TextTruncated">Whether the text was shortened.</param>
/// <param name="Links">Links extracted from the message.</param>
internal sealed record SearchMessageDto(
    [property: JsonPropertyName("link")] string Link,
    [property: JsonPropertyName("chat")] string Chat,
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("textTruncated")] bool TextTruncated,
    [property: JsonPropertyName("links")] IReadOnlyList<string> Links);
