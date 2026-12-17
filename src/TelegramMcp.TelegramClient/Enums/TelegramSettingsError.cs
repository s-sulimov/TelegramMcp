namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Problem found in the Telegram client settings.</summary>
internal enum TelegramSettingsError
{
    /// <summary>The settings are valid.</summary>
    None,

    /// <summary>The Telegram session file does not exist.</summary>
    SessionNotFound,

    /// <summary>The Telegram application settings are invalid.</summary>
    InvalidConfiguration,
}
