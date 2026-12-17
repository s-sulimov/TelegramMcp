namespace Sulimov.TelegramMcp.TelegramClient;

using TL;

/// <summary>Telegram client wrapper to mock Telegram calls in tests.</summary>
internal interface ITelegramClientWrapper : IDisposable
{
    /// <summary>Checks the session file and the Telegram application settings.</summary>
    /// <returns>The found problem and its safe description, or <see cref="TelegramSettingsError.None"/>.</returns>
    (TelegramSettingsError Error, string? Description) ValidateSettings();

    /// <summary>Creates the Telegram client on first use and checks that its session has an authorized user.</summary>
    /// <returns><see langword="true"/> if the session has an authorized user.</returns>
    bool IsAuthorized();

    /// <summary>Connects to Telegram if the connection is not established yet.</summary>
    /// <returns>A task that completes when the client is connected.</returns>
    Task ConnectAsync();

    /// <summary>Loads the user's Telegram folders.</summary>
    /// <returns>The folders of the authorized user.</returns>
    Task<Messages_DialogFilters> GetDialogFiltersAsync();

    /// <summary>Searches messages of one chat.</summary>
    /// <param name="peer">Chat to search in.</param>
    /// <param name="query">Text to search for.</param>
    /// <param name="minDate">Exclusive lower bound of the message date.</param>
    /// <param name="maxDate">Exclusive upper bound of the message date.</param>
    /// <param name="offsetId">Identifier of the message to continue from, or 0 for the newest one.</param>
    /// <param name="limit">Maximum number of messages to return.</param>
    /// <returns>The found messages with their chats and users.</returns>
    Task<Messages_MessagesBase> SearchMessagesAsync(
        InputPeer peer,
        string query,
        DateTime minDate,
        DateTime maxDate,
        int offsetId,
        int limit);
}
