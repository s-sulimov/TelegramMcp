namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Provides Telegram session file path helpers.</summary>
internal static class TelegramSessionPathHelper
{
    /// <summary>Resolves the Telegram session file path.</summary>
    /// <param name="sessionPathName">The configured session file path, if any.</param>
    /// <returns>The configured path, or the session file next to the application when no path is configured.</returns>
    internal static string Resolve(string? sessionPathName) =>
        sessionPathName ?? Path.Combine(AppContext.BaseDirectory, TelegramConstants.SessionFileName);
}
