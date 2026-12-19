namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>A chat in a Telegram folder.</summary>
/// <param name="Id">The chat identifier.</param>
/// <param name="Messages">The messages of the chat.</param>
internal sealed record FakeChat(long Id, params FakeMessage[] Messages)
{
    /// <summary>Gets the chat kind.</summary>
    public FakeChatKind Kind { get; init; }

    /// <summary>Gets the public name of the chat, or <see langword="null"/> for a private channel.</summary>
    public string? Username { get; init; } = $"channel{Id}";

    /// <summary>Gets the chat title.</summary>
    public string Title { get; init; } = $"Chat {Id}";

    /// <summary>Gets a value indicating whether the chat is pinned in the folder.</summary>
    public bool IsPinned { get; init; }

    /// <summary>Gets the failure of the message search in the chat.</summary>
    public FakeFailure? SearchFailure { get; init; }
}
