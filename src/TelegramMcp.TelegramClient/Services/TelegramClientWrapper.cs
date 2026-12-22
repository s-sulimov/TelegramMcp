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
    public Task ConnectAsync() =>
        (this.Client ?? throw new InvalidOperationException(NotAuthorizedMessage)).ConnectAsync();

    /// <inheritdoc/>
    public Task<Messages_DialogFilters> GetDialogFiltersAsync() =>
        (this.Client ?? throw new InvalidOperationException(NotAuthorizedMessage)).Messages_GetDialogFilters();

    /// <inheritdoc/>
    public Task<Messages_MessagesBase> SearchMessagesAsync(
        InputPeer peer,
        string query,
        DateTime minDate,
        DateTime maxDate,
        int offsetId,
        int limit) =>
        (this.Client ?? throw new InvalidOperationException(NotAuthorizedMessage)).Messages_Search(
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
