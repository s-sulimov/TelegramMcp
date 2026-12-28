namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>A Telegram message found by a folder search.</summary>
/// <param name="Link">Link to the message.</param>
/// <param name="ChatTitle">Title of the chat containing the message.</param>
/// <param name="Date">Message timestamp.</param>
/// <param name="Text">Message text.</param>
/// <param name="Links">Links extracted from the message.</param>
public sealed record FoundMessage(
    string Link,
    string ChatTitle,
    DateTimeOffset Date,
    string Text,
    IReadOnlyList<string> Links);
