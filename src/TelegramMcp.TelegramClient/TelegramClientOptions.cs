namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Configuration used by the Telegram client.</summary>
public sealed class TelegramClientOptions
{
    /// <summary>Optional warning callback used by the Telegram client.</summary>
    public Action<string>? Warning { get; set; }

    /// <summary>Telegram application id.</summary>
    public int ApiId { get; set; }

    /// <summary>Telegram application hash.</summary>
    public string ApiHash { get; set; } = "";

    /// <summary>Account phone number.</summary>
    public string Phone { get; set; } = "";

    /// <summary>Session file path.</summary>
    public string SessionPathName { get; set; } = Path.Combine(AppContext.BaseDirectory, "telegram.session");

    /// <summary>Maximum number of matches stored for one search.</summary>
    public int MaxMatches { get; set; } = 1000;

    /// <summary>Maximum number of parallel Telegram searches.</summary>
    public int MaxParallelSearches { get; set; } = 4;

    /// <summary>Search-result cache lifetime.</summary>
    public TimeSpan SearchCacheTtl { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Maximum number of cached result sets.</summary>
    public int SearchCacheCapacity { get; set; } = 20;

    internal static string? NormalizeApiHash(string? apiHash)
    {
        var normalized = apiHash?.Trim();
        return normalized is { Length: 32 } && normalized.All(Uri.IsHexDigit) ? normalized : null;
    }
}
