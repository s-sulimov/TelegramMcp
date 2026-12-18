namespace Sulimov.TelegramMcp.TelegramClient;

using TL;
using WTelegram;

/// <summary>Telegram authorization made through WTelegramClient.</summary>
public sealed class TelegramAuthorizationClientWrapper : ITelegramAuthorizationClientWrapper
{
    private readonly string sessionPathName;

    /// <summary>Initializes a new instance of the <see cref="TelegramAuthorizationClientWrapper"/> class.</summary>
    /// <param name="sessionPathName">Telegram session file path; defaults to the session file next to the application.</param>
    public TelegramAuthorizationClientWrapper(string? sessionPathName = null)
    {
        this.sessionPathName = TelegramSessionPathHelper.Resolve(sessionPathName);
    }

    /// <inheritdoc/>
    public async Task<User> LoginAsync(string apiId, string apiHash, string phoneNumber)
    {
        // Returning null for verification_code and password makes the library prompt for them in the console.
        using Client client = new(requestedValue => requestedValue switch
        {
            TelegramConstants.ApiIdKey => apiId,
            TelegramConstants.ApiHashKey => apiHash,
            TelegramConstants.PhoneNumberKey => phoneNumber,
            TelegramConstants.SessionPathNameKey => this.sessionPathName,
            _ => null,
        });
        return await client.LoginUserIfNeeded();
    }
}
