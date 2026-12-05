namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Configuration used by the Telegram client.</summary>
public sealed class TelegramClientOptions
{
    /// <summary>Gets or sets optional warning callback used by the Telegram client.</summary>
    public Action<string>? Warning { get; set; }

    /// <summary>Gets or sets telegram application id.</summary>
    public int ApiId { get; set; }

    /// <summary>Gets or sets telegram application hash.</summary>
    public string ApiHash { get; set; } = string.Empty;

    /// <summary>Gets or sets account phone number.</summary>
    public string Phone { get; set; } = string.Empty;

    /// <summary>Gets or sets session file path.</summary>
    public string SessionPathName { get; set; } = Path.Combine(AppContext.BaseDirectory, "telegram.session");

    /// <summary>Gets or sets maximum number of matches stored for one search.</summary>
    public int MaxMatches { get; set; } = 1000;

    /// <summary>Gets or sets maximum number of parallel Telegram searches.</summary>
    public int MaxParallelSearches { get; set; } = 4;

    /// <summary>Gets or sets search-result cache lifetime.</summary>
    public TimeSpan SearchCacheTtl { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Gets or sets maximum number of cached result sets.</summary>
    public int SearchCacheCapacity { get; set; } = 20;

    /// <summary>Validates and normalizes a Telegram application hash.</summary>
    /// <param name="apiHash">The hash to normalize.</param>
    /// <returns>The normalized hash, or <see langword="null"/> if invalid.</returns>
    internal static string? NormalizeApiHash(string? apiHash)
    {
        var normalized = apiHash?.Trim();
        return normalized is { Length: 32 } && normalized.All(Uri.IsHexDigit) ? normalized : null;
    }
}
