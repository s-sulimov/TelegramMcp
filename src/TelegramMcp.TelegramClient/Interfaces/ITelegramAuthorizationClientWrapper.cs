namespace Sulimov.TelegramMcp.TelegramClient;

using TL;

/// <summary>Telegram client calls used by the account authorization.</summary>
public interface ITelegramAuthorizationClientWrapper
{
    /// <summary>
    /// Logs the account in to Telegram and saves the session. The verification code and the two-step
    /// verification password, if required, are requested interactively from the console.
    /// </summary>
    /// <param name="apiId">The Telegram application identifier.</param>
    /// <param name="apiHash">The Telegram application hash.</param>
    /// <param name="phoneNumber">The account phone number.</param>
    /// <returns>The authorized user.</returns>
    Task<User> LoginAsync(string apiId, string apiHash, string phoneNumber);
}
