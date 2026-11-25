namespace Sulimov.TelegramMcp.TelegramClient;

using WTelegram;

/// <inheritdoc/>
public sealed class AuthorizationService : IAuthorizationService
{
    /// <inheritdoc/>
    public async Task<string> AuthorizeAsync(string apiId, string apiHash, string phoneNumber)
    {
        var sessionPath = Path.Combine(AppContext.BaseDirectory, "telegram.session");

        // Returning null for verification_code and password makes the library prompt for them in the console.
        using var client = new Client(what => what switch
        {
            "api_id" => apiId,
            "api_hash" => apiHash,
            "phone_number" => phoneNumber,
            "session_pathname" => sessionPath,
            _ => null,
        });

        try
        {
            var user = await client.LoginUserIfNeeded();
            return $"Authorized as {user}.";
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }
}
