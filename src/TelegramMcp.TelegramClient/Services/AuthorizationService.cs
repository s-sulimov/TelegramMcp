
using WTelegram;

namespace Sulimov.TelegramMcp.TelegramClient;
/// <inheritdoc/>
public sealed class AuthorizationService : IAuthorizationService
{
    /// <summary>Default Telegram session file name.</summary>
    public const string SessionFileName = "telegram.session";

    /// <inheritdoc/>
    public async Task<string> AuthorizeAsync(string apiId, string apiHash, string phoneNumber)
    {
        var sessionPath = Path.Combine(AppContext.BaseDirectory, SessionFileName);

        var normalizedApiHash = TelegramClientOptions.NormalizeApiHash(apiHash);
        if (normalizedApiHash is null)
        {
            return "Error: Telegram ApiHash must contain exactly 32 hexadecimal characters.";
        }

        try
        {
            // Returning null for verification_code and password makes the library prompt for them in the console.
            using Client client = new(what => what switch
            {
                "api_id" => apiId,
                "api_hash" => normalizedApiHash,
                "phone_number" => phoneNumber,
                "session_pathname" => sessionPath,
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
