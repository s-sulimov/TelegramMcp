namespace Sulimov.TelegramMcp.TelegramClient;

using TL;
using WTelegram;

/// <summary>Telegram client calls made through WTelegramClient.</summary>
public sealed class TelegramClientWrapper : ITelegramClientWrapper
{
    private const string NotAuthorizedMessage = "The Telegram client is not authorized.";

    private readonly TelegramClientOptions options;
    private readonly string sessionPathName;
    private readonly Lock clientLock = new();
    private bool disposed;

    /// <summary>Initializes a new instance of the <see cref="TelegramClientWrapper"/> class.</summary>
    /// <param name="options">Telegram client settings.</param>
    /// <param name="sessionPathName">Telegram session file path; defaults to the session file next to the application.</param>
    public TelegramClientWrapper(TelegramClientOptions options, string? sessionPathName = null)
    {
        this.options = options;
        this.sessionPathName = TelegramSessionPathHelper.Resolve(sessionPathName);
    }

    /// <summary>Gets the client. It is created on first use and is null if the session has no authorized user.</summary>
    private Client? Client
    {
        get
        {
            lock (this.clientLock)
            {
                if (field is not null || this.disposed)
                {
                    return field;
                }

                Client telegram = new(this.ConfigureClient);
                if (telegram.UserId == 0)
                {
                    telegram.Dispose();
                    return null;
                }

                return field = telegram;
            }
        }
    }

    /// <inheritdoc/>
    public (TelegramSettingsError Error, string? Description) ValidateSettings()
    {
        var apiIdValid = int.TryParse(this.options.ApiId, out var apiId) && apiId > 0;
        return (File.Exists(this.sessionPathName), apiIdValid, TelegramApiHashHelper.Normalize(this.options.ApiHash)) switch
        {
            (false, _, _) => (TelegramSettingsError.SessionNotFound, "Telegram session file was not found."),
            (_, false, _) => (TelegramSettingsError.InvalidConfiguration, "Telegram ApiId must be a positive number."),
            (_, _, null) => (TelegramSettingsError.InvalidConfiguration, "Telegram ApiHash must contain exactly 32 hexadecimal characters."),
            _ => (TelegramSettingsError.None, null),
        };
    }

    /// <inheritdoc/>
    public bool IsAuthorized() => this.Client is not null;

    /// <inheritdoc/>
    public Task ConnectAsync() => this.GetAuthorizedClient().ConnectAsync();

    /// <inheritdoc/>
    public async Task<Messages_DialogFilters> GetDialogFiltersAsync()
    {
        Client telegram = await this.GetConnectedClientAsync();
        return await telegram.Messages_GetDialogFilters();
    }

    /// <inheritdoc/>
    public async Task<Messages_MessagesBase> SearchMessagesAsync(
        InputPeer peer,
        string query,
        DateTime minDate,
        DateTime maxDate,
        int offsetId,
        int limit)
    {
        Client telegram = await this.GetConnectedClientAsync();
        return await telegram.Messages_Search(
            peer: peer,
            q: query,
            filter: null,
            min_date: minDate,
            max_date: maxDate,
            offset_id: offsetId,
            add_offset: 0,
            limit: limit,
            max_id: 0,
            min_id: 0,
            hash: 0,
            from_id: null,
            top_msg_id: null,
            saved_peer_id: null,
            saved_reaction: []);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (this.clientLock)
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            this.Client?.Dispose();
        }
    }

    private Client GetAuthorizedClient() =>
        this.Client ?? throw new InvalidOperationException(NotAuthorizedMessage);

    /// <summary>
    /// Gets the client for a request and makes sure that it is connected. WTelegramClient keeps a request without a connection
    /// waiting forever, so the failure of the connection is thrown instead.
    /// </summary>
    /// <returns>The connected client.</returns>
    private async Task<Client> GetConnectedClientAsync()
    {
        Client telegram = this.GetAuthorizedClient();
        await telegram.ConnectAsync();
        return telegram;
    }

    private string? ConfigureClient(string requestedValue)
    {
        return requestedValue switch
        {
            TelegramConstants.ApiIdKey => this.options.ApiId,
            TelegramConstants.ApiHashKey => this.options.ApiHash.Trim(),
            TelegramConstants.SessionPathNameKey => this.sessionPathName,

            // An empty value keeps WTelegramClient from asking for it in the console.
            TelegramConstants.PhoneNumberKey or
                TelegramConstants.VerificationCodeKey or
                TelegramConstants.EmailVerificationCodeKey or
                TelegramConstants.PasswordKey => string.Empty,
            _ => null,
        };
    }
}
