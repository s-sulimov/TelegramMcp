namespace Sulimov.TelegramMcp.TelegramClient;

/// <inheritdoc/>
public sealed class AuthorizationService : IAuthorizationService
{
    private readonly ITelegramAuthorizationClientWrapper telegramClient;

    /// <summary>Initializes a new instance of the <see cref="AuthorizationService"/> class.</summary>
    /// <param name="telegramClient">Telegram client wrapper used for the login.</param>
    public AuthorizationService(ITelegramAuthorizationClientWrapper telegramClient)
    {
        this.telegramClient = telegramClient;
    }

    /// <inheritdoc/>
    public async Task<string> AuthorizeAsync(string apiId, string apiHash, string phoneNumber)
    {
        var normalizedApiHash = TelegramApiHashHelper.Normalize(apiHash);
        if (normalizedApiHash is null)
        {
            return "Error: Telegram ApiHash must contain exactly 32 hexadecimal characters.";
        }

        try
        {
            TL.User user = await this.telegramClient.LoginAsync(apiId, normalizedApiHash, phoneNumber);
            return $"Authorized as {user}.";
        }
        catch (Exception exception)
        {
            return $"Error: {exception.Message}";
        }
    }
}
