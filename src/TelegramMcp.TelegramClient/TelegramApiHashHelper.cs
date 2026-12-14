namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Provides Telegram application hash helpers.</summary>
public static class TelegramApiHashHelper
{
    /// <summary>Normalizes and validates a Telegram application hash.</summary>
    /// <param name="apiHash">The hash to normalize.</param>
    /// <returns>The normalized hash, or <see langword="null"/> if invalid.</returns>
    public static string? Normalize(string? apiHash)
    {
        var normalized = apiHash?.Trim();
        return normalized is { Length: 32 } && normalized.All(Uri.IsHexDigit) ? normalized : null;
    }
}
