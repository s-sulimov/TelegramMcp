namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Outcome of a folder search or page request.</summary>
public enum FolderSearchStatus
{
    /// <summary>A page was returned.</summary>
    Success,

    /// <summary>The Telegram session is not authorized.</summary>
    NotAuthorized,

    /// <summary>The requested folder was not found.</summary>
    FolderNotFound,

    /// <summary>The search result is unknown or expired.</summary>
    CursorExpired,

    /// <summary>The Telegram client configuration is invalid.</summary>
    InvalidConfiguration,

    /// <summary>A Telegram request failed.</summary>
    TelegramError,
}
