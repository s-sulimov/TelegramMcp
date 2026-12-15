namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Provides Telegram application hash helpers.</summary>
internal static class TelegramApiHashHelper
{
    /// <summary>Normalizes and validates a Telegram application hash.</summary>
    /// <param name="apiHash">The hash to normalize.</param>
    /// <returns>The normalized hash, or <see langword="null"/> if invalid.</returns>
    internal static string? Normalize(string? apiHash)
    {
        var normalizedHash = apiHash?.Trim();
        return normalizedHash is { Length: 32 } && normalizedHash.All(Uri.IsHexDigit) ? normalizedHash : null;
    }
}
