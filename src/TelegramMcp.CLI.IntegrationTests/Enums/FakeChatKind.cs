namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>The kind of a chat in a Telegram folder.</summary>
internal enum FakeChatKind
{
    /// <summary>A channel or a supergroup.</summary>
    Channel,

    /// <summary>A basic group.</summary>
    BasicGroup,

    /// <summary>A dialog with a user.</summary>
    PrivateDialog,
}
