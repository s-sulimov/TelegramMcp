namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>A message in a Telegram chat.</summary>
/// <param name="Id">The message identifier.</param>
/// <param name="Text">The message text, or <see langword="null"/> for a message with media only.</param>
/// <param name="Date">The message date in UTC.</param>
internal sealed record FakeMessage(int Id, string? Text, DateTime Date)
{
    /// <summary>Gets the identifier of the forum topic that contains the message.</summary>
    public int? TopicId { get; init; }

    /// <summary>Gets the part of the text that Telegram marks as a URL.</summary>
    public string? UrlInText { get; init; }

    /// <summary>Gets the URL that Telegram attaches to the whole text.</summary>
    public string? TextLinkUrl { get; init; }

    /// <summary>Gets the URL of the web page preview.</summary>
    public string? WebPageUrl { get; init; }
}
