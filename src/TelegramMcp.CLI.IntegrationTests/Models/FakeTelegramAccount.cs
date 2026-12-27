namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using NSubstitute;
using Sulimov.TelegramMcp.TelegramClient;
using TL;

/// <summary>A Telegram account that the mock of <see cref="ITelegramClientWrapper"/> works with.</summary>
/// <param name="Folders">The folders of the account.</param>
internal sealed record FakeTelegramAccount(params FakeFolder[] Folders)
{
    /// <summary>Gets the settings error found before the connection.</summary>
    public TelegramSettingsError SettingsError { get; init; }

    /// <summary>Gets the description of the settings error.</summary>
    public string? SettingsErrorDescription { get; init; }

    /// <summary>Gets a value indicating whether the session has an authorized user.</summary>
    public bool IsAuthorized { get; init; } = true;

    /// <summary>Gets a value indicating whether another process holds the session file.</summary>
    public bool IsSessionFileInUse { get; init; }

    /// <summary>Gets the failure of the connection.</summary>
    public FakeFailure? ConnectFailure { get; init; }

    /// <summary>Gets the messages that the Telegram library logs while connecting, by their level.</summary>
    public IReadOnlyDictionary<int, string> LibraryLog { get; init; } = new Dictionary<int, string>();

    /// <summary>Gets the failure of the folder list request.</summary>
    public FakeFailure? GetFoldersFailure { get; init; }

    /// <summary>Gets the duration of one message search in milliseconds.</summary>
    public int SearchDuration { get; init; }

    /// <summary>Sets up the mock to answer like Telegram with the data of the account.</summary>
    /// <param name="telegramClient">The mock to set up.</param>
    /// <param name="account">The account.</param>
    internal static void SetUp(ITelegramClientWrapper telegramClient, FakeTelegramAccount account)
    {
        telegramClient.ValidateSettings().Returns((account.SettingsError, account.SettingsErrorDescription));
        telegramClient.IsAuthorized().Returns(_ => account.IsSessionFileInUse
            ? throw new IOException("The file is being used by another process.")
            : account.IsAuthorized);
        telegramClient.ConnectAsync().Returns(_ => account.Connect());
        telegramClient.GetDialogFiltersAsync().Returns(_ => CreateResponse(account.CreateDialogFilters(), account.GetFoldersFailure));
        telegramClient.SearchMessagesAsync(default!, default!, default, default, default, default)
            .ReturnsForAnyArgs(call => account.SearchMessagesAsync(
                call.Arg<InputPeer>(), call.Arg<string>(), call.ArgAt<int>(4), call.ArgAt<int>(5)));
    }

    private static Task<TResponse> CreateResponse<TResponse>(TResponse response, FakeFailure? failure) =>
        failure is null ? Task.FromResult(response) : Task.FromException<TResponse>(failure.CreateException());

    private static DialogFilter CreateDialogFilter(FakeFolder folder) => new()
    {
        title = new TextWithEntities { text = folder.Title, entities = [] },
        include_peers = [.. folder.Chats.Where(chat => !chat.IsPinned).Select(CreatePeer)],
        pinned_peers = [.. folder.Chats.Where(chat => chat.IsPinned).Select(CreatePeer)],
        exclude_peers = [],
    };

    private static InputPeer CreatePeer(FakeChat chat) => chat.Kind switch
    {
        FakeChatKind.BasicGroup => new InputPeerChat(chat.Id),
        FakeChatKind.PrivateDialog => new InputPeerUser(chat.Id, 0),
        _ => new InputPeerChannel(chat.Id, 0),
    };

    private static Message CreateMessage(FakeChat chat, FakeMessage message) => new()
    {
        id = message.Id,
        peer_id = new PeerChannel { channel_id = chat.Id },
        date = message.Date,
        message = message.Text,
        entities = CreateEntities(message),
        media = message.WebPageUrl is null ? null : new MessageMediaWebPage { webpage = new WebPage { url = message.WebPageUrl } },
        reply_to = message.TopicId is null
            ? null
            : new MessageReplyHeader { flags = MessageReplyHeader.Flags.forum_topic, reply_to_msg_id = message.TopicId.Value },
    };

    private static MessageEntity[] CreateEntities(FakeMessage message)
    {
        List<MessageEntity> entities = [];
        if (message.UrlInText is not null)
        {
            var offset = message.Text!.IndexOf(message.UrlInText, StringComparison.Ordinal);
            entities.Add(new MessageEntityUrl { offset = offset, length = message.UrlInText.Length });
        }

        if (message.TextLinkUrl is not null)
        {
            entities.Add(new MessageEntityTextUrl { offset = 0, length = message.Text!.Length, url = message.TextLinkUrl });
        }

        return [.. entities];
    }

    private Task<bool> Connect()
    {
        foreach ((var level, var message) in this.LibraryLog)
        {
            WTelegram.Helpers.Log(level, message);
        }

        return CreateResponse(true, this.ConnectFailure);
    }

    private Messages_DialogFilters CreateDialogFilters() =>
        new() { filters = [null, .. this.Folders.Select(CreateDialogFilter)] };

    /// <summary>
    /// Returns a page of the messages that contain the query. A message without text matches any query.
    /// The period is not applied, because the CLI must not rely on Telegram to apply it.
    /// </summary>
    private async Task<Messages_MessagesBase> SearchMessagesAsync(InputPeer peer, string query, int offsetId, int limit)
    {
        await Task.Delay(this.SearchDuration);
        FakeChat chat = this.Folders.SelectMany(folder => folder.Chats).First(chat => chat.Id == peer.ID);
        if (chat.SearchFailure is not null)
        {
            throw chat.SearchFailure.CreateException();
        }

        IEnumerable<FakeMessage> messages = chat.Messages
            .Where(message => message.Text?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? true)
            .Where(message => offsetId == 0 || message.Id < offsetId)
            .OrderByDescending(message => message.Id)
            .Take(limit);
        return new Messages_Messages
        {
            messages = [.. messages.Select(message => CreateMessage(chat, message))],
            chats = new Dictionary<long, ChatBase>
            {
                [chat.Id] = new Channel { id = chat.Id, title = chat.Title, username = chat.Username },
            },
            users = [],
        };
    }
}
