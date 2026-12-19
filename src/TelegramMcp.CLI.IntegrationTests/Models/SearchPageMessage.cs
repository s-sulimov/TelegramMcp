namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>A found message.</summary>
/// <param name="Link">The link to the message.</param>
/// <param name="Chat">The chat title.</param>
/// <param name="Date">The message date.</param>
/// <param name="Text">The message text.</param>
/// <param name="TextTruncated">Whether the text is cut.</param>
/// <param name="Links">The links from the message.</param>
internal sealed record SearchPageMessage(string Link, string Chat, string Date, string Text, bool TextTruncated, string[] Links);
