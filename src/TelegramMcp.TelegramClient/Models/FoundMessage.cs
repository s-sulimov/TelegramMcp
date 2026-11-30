namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>A Telegram message found by a folder search.</summary>
public sealed record FoundMessage(
    string Link,
    string ChatTitle,
    DateTimeOffset Date,
    string Text,
    IReadOnlyList<string> Links);
