namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Configuration keys and default values used by the Telegram client.</summary>
internal static class TelegramConstants
{
    /// <summary>Gets the default Telegram session file name.</summary>
    internal const string SessionFileName = "telegram.session";

    /// <summary>Gets the Telegram application ID configuration key.</summary>
    internal const string ApiIdKey = "api_id";

    /// <summary>Gets the Telegram application hash configuration key.</summary>
    internal const string ApiHashKey = "api_hash";

    /// <summary>Gets the Telegram phone number configuration key.</summary>
    internal const string PhoneNumberKey = "phone_number";

    /// <summary>Gets the Telegram session path configuration key.</summary>
    internal const string SessionPathNameKey = "session_pathname";

    /// <summary>Gets the Telegram verification code configuration key.</summary>
    internal const string VerificationCodeKey = "verification_code";

    /// <summary>Gets the Telegram email verification code configuration key.</summary>
    internal const string EmailVerificationCodeKey = "email_verification_code";

    /// <summary>Gets the Telegram password configuration key.</summary>
    internal const string PasswordKey = "password";
}
