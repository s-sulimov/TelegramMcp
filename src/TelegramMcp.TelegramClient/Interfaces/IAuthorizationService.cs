namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>
/// Telegram authorization service.
/// </summary>
public interface IAuthorizationService
{
    /// <summary>
    /// Authorizes the account in Telegram. The verification code and the two-step verification password,
    /// if required, are requested interactively from the console.
    /// </summary>
    /// <param name="apiId">The Telegram application identifier.</param>
    /// <param name="apiHash">The Telegram application hash.</param>
    /// <param name="phoneNumber">The account phone number to authorize.</param>
    /// <returns>A string containing the telegram response.</returns>
    Task<string> AuthorizeAsync(string apiId, string apiHash, string phoneNumber);
}
