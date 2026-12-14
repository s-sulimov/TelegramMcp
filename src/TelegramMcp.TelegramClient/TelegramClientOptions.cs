namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Configuration used by the Telegram client.</summary>
public sealed class TelegramClientOptions
{
    /// <summary>Gets or sets telegram application id.</summary>
    public string ApiId { get; set; } = string.Empty;

    /// <summary>Gets or sets telegram application hash.</summary>
    public string ApiHash { get; set; } = string.Empty;

    /// <summary>Gets or sets account phone number.</summary>
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>Gets or sets maximum number of parallel Telegram searches.</summary>
    public int MaxParallelSearches { get; set; } = 4;
}
