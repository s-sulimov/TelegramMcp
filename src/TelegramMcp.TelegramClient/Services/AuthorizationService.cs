namespace Sulimov.TelegramMcp.TelegramClient;

using WTelegram;

/// <inheritdoc/>
public sealed class AuthorizationService : IAuthorizationService
{
    /// <inheritdoc/>
    public async Task<string> AuthorizeAsync(string apiId, string apiHash, string phoneNumber)
    {
        var sessionPath = Path.Combine(AppContext.BaseDirectory, TelegramConstants.SessionFileName);

        var normalizedApiHash = TelegramApiHashHelper.Normalize(apiHash);
        if (normalizedApiHash is null)
        {
            return "Error: Telegram ApiHash must contain exactly 32 hexadecimal characters.";
        }

        try
        {
            // Returning null for verification_code and password makes the library prompt for them in the console.
            using Client client = new(what => what switch
            {
                TelegramConstants.ApiIdKey => apiId,
                TelegramConstants.ApiHashKey => normalizedApiHash,
                TelegramConstants.PhoneNumberKey => phoneNumber,
                TelegramConstants.SessionPathNameKey => sessionPath,
                _ => null,
            });
            TL.User user = await client.LoginUserIfNeeded();
            return $"Authorized as {user}.";
        }
        catch (Exception exception)
        {
            return $"Error: {exception.Message}";
        }
    }
}
