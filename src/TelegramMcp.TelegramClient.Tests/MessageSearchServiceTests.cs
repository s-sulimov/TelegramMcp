namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TL;
using WTelegram;

[TestClass]
public sealed class MessageSearchServiceTests
{
    private const string FolderTitle = "News";
    private const long FirstChannelId = 10;
    private const long SecondChannelId = 20;
    private const long BasicGroupId = 30;
    private const long PrivateDialogUserId = 40;
    private const int TelegramSearchPageSize = 100;

    private static readonly DateTimeOffset PeriodStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset PeriodEnd = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset MessageDate = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] SingleKeyword = ["alpha"];
    private static readonly string[] AvailableFolders = ["Work", "Friends"];
    private static readonly string[] BasicGroupSkippedChats = ["InputPeerChat 30"];
    private static readonly string[] PrivateDialogAndBasicGroupSkippedChats = ["InputPeerUser 40", "InputPeerChat 30"];
    private static readonly string[] SingleMessageLink = ["https://t.me/channel10/1"];

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMessagesAreFound_OrdersNewestFirstAndEqualDatesByLink()
    {
        // Arrange
        string[] messagesLinks =
        [
            "https://t.me/channel10/2",
            "https://t.me/channel10/3",
            "https://t.me/channel10/1",
        ];
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-1), "alpha one"),
                CreateMessage(3, FirstChannelId, MessageDate, "alpha three"),
                CreateMessage(2, FirstChannelId, MessageDate, "alpha two")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        CollectionAssert.AreEqual(messagesLinks, GetLinks(result));
        Assert.IsFalse(result.Page!.Truncated);
        Assert.IsTrue(result.Page.Complete);
        Assert.AreEqual(0, result.Page.SkippedChats.Count);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenKeywordsFindSameMessage_RemovesDuplicates()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha beta")));
        SetUpSearch(
            telegramClient,
            channel,
            "beta",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha beta")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(["alpha", "beta"]), CancellationToken.None);

        // Assert
        Assert.AreEqual(1, result.Page!.TotalFound);
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
        Assert.IsFalse(result.Page.Truncated);
        Assert.IsTrue(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMaxMatchesExceeded_KeepsNewestMessagesAndMarksResultTruncated()
    {
        // Arrange
        string[] messagesLinks =
        [
            "https://t.me/channel10/3",
            "https://t.me/channel10/2",
        ];
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(3, FirstChannelId, MessageDate, "alpha three"),
                CreateMessage(2, FirstChannelId, MessageDate.AddHours(-1), "alpha two"),
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-2), "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 2),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(2, result.Page!.TotalFound);
        CollectionAssert.AreEqual(messagesLinks, GetLinks(result));
        Assert.IsTrue(result.Page.Truncated);
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMatchesEqualMaxMatches_DoesNotMarkResultTruncated()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(2, FirstChannelId, MessageDate, "alpha two"),
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-1), "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 2),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(2, result.Page!.TotalFound);
        Assert.IsFalse(result.Page.Truncated);
        Assert.IsTrue(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMatchModeIsAll_SearchesLongestKeywordAndChecksOthersLocally()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(1, FirstChannelId, MessageDate, "alpha AB"),
                CreateMessage(2, FirstChannelId, MessageDate, "alpha only")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(["ab", "alpha"], MatchMode.All),
            CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            Arg.Any<InputPeer>(),
            "ab",
            Arg.Any<DateTime>(),
            Arg.Any<DateTime>(),
            Arg.Any<int>(),
            Arg.Any<int>());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMessagesAreOutsideRequestedPeriod_DropsThem()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(1, FirstChannelId, MessageDate, "alpha inside"),
                CreateMessage(2, FirstChannelId, PeriodEnd.AddSeconds(1), "alpha after"),
                CreateMessage(3, FirstChannelId, PeriodStart.AddSeconds(-1), "alpha before")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatSearchFails_ReturnsPartialResultWithWarning()
    {
        // Arrange
        InputPeerChannel failingChannel = new(FirstChannelId, 0);
        InputPeerChannel workingChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            CreateFolder(FolderTitle, failingChannel, workingChannel));
        telegramClient
            .SearchMessagesAsync(failingChannel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new WTException("search failed")));
        SetUpSearch(
            telegramClient,
            workingChannel,
            "alpha",
            CreateSearchResponse(SecondChannelId, CreateMessage(1, SecondChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(1, result.Page!.TotalFound);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, nameof(WTException)), result.Page.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatHasNoSupportedLink_ReportsItAsSkippedAndKeepsResultComplete()
    {
        // Arrange
        InputPeerChat basicGroup = new(BasicGroupId);
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, basicGroup, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
        CollectionAssert.AreEqual(BasicGroupSkippedChats, result.Page!.SkippedChats.ToArray());
        Assert.AreEqual(0, result.Page.Warnings.Count);
        Assert.IsTrue(result.Page.Complete);
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            basicGroup,
            Arg.Any<string>(),
            Arg.Any<DateTime>(),
            Arg.Any<DateTime>(),
            Arg.Any<int>(),
            Arg.Any<int>());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenFolderHasPrivateDialogsAndBasicGroups_ReportsThemAsSkippedInFolderOrder()
    {
        // Arrange
        InputPeerUser privateDialog = new(PrivateDialogUserId, 0);
        InputPeerChat basicGroup = new(BasicGroupId);
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            CreateFolder(FolderTitle, privateDialog, channel, basicGroup));
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(PrivateDialogAndBasicGroupSkippedChats, result.Page!.SkippedChats.ToArray());
        Assert.IsTrue(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSkippedChatIsAlsoPinned_ReportsItOnce()
    {
        // Arrange
        InputPeerUser pinnedPrivateDialog = new(PrivateDialogUserId, 0);
        InputPeerChat includedBasicGroup = new(BasicGroupId);
        InputPeerChat pinnedBasicGroup = new(BasicGroupId);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            CreateFolderWithPinnedPeers(FolderTitle, [includedBasicGroup], [pinnedBasicGroup, pinnedPrivateDialog]));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEquivalent(PrivateDialogAndBasicGroupSkippedChats, result.Page!.SkippedChats.ToArray());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenAllChatsAreSkipped_ReturnsCompleteEmptyResult()
    {
        // Arrange
        InputPeerUser privateDialog = new(PrivateDialogUserId, 0);
        InputPeerChat basicGroup = new(BasicGroupId);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, privateDialog, basicGroup));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(0, result.Page!.TotalFound);
        CollectionAssert.AreEqual(PrivateDialogAndBasicGroupSkippedChats, result.Page.SkippedChats.ToArray());
        Assert.AreEqual(0, result.Page.Warnings.Count);
        Assert.IsTrue(result.Page.Complete);
        await telegramClient.DidNotReceiveWithAnyArgs().SearchMessagesAsync(default!, default!, default, default, default, default);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatIsSkippedAndAnotherChatFails_KeepsSkippedChatsSeparateFromWarnings()
    {
        // Arrange
        InputPeerChat basicGroup = new(BasicGroupId);
        InputPeerChannel failingChannel = new(FirstChannelId, 0);
        InputPeerChannel workingChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, basicGroup, failingChannel, workingChannel));
        SetUpSearch(telegramClient, workingChannel, "alpha", CreateSearchResponse(SecondChannelId));
        telegramClient
            .SearchMessagesAsync(failingChannel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new WTException("search failed")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(BasicGroupSkippedChats, result.Page!.SkippedChats.ToArray());
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, nameof(WTException)), result.Page.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task GetPageAsync_WhenSearchHasSkippedChats_ReturnsThemOnEveryPage()
    {
        // Arrange
        InputPeerChat basicGroup = new(BasicGroupId);
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, basicGroup, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(2, FirstChannelId, MessageDate, "alpha two"),
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-1), "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult firstPage = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, pageSize: 1),
            CancellationToken.None);

        // Act
        FolderSearchResult secondPage = await service.GetPageAsync(firstPage.Page!.SearchId, 1, CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(BasicGroupSkippedChats, firstPage.Page.SkippedChats.ToArray());
        CollectionAssert.AreEqual(BasicGroupSkippedChats, secondPage.Page!.SkippedChats.ToArray());
        Assert.IsTrue(secondPage.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenFolderIsNotFound_ReturnsAvailableFolders()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            CreateFolder(AvailableFolders[0]),
            CreateFolder(AvailableFolders[1]));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.FolderNotFound, result.Status);
        CollectionAssert.AreEqual(AvailableFolders, result.AvailableFolders.ToArray());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenFoldersHaveNoTitle_ExcludesThemFromAvailableFolders()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            null!,
            CreateFolder(AvailableFolders[0]),
            CreateFolder(string.Empty),
            CreateFolder(" "),
            CreateFolder(AvailableFolders[1]));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.FolderNotFound, result.Status);
        CollectionAssert.AreEqual(AvailableFolders, result.AvailableFolders.ToArray());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSessionIsNotFound_ReturnsNotAuthorized()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        telegramClient.ValidateSettings().Returns((TelegramSettingsError.SessionNotFound, "Telegram session file was not found."));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
        telegramClient.DidNotReceive().IsAuthorized();
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenConfigurationIsInvalid_ReturnsInvalidConfigurationWithDescription()
    {
        // Arrange
        const string description = "Telegram ApiId must be a positive number.";
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        telegramClient.ValidateSettings().Returns((TelegramSettingsError.InvalidConfiguration, description));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.InvalidConfiguration, result.Status);
        Assert.AreEqual(description, result.Details);
        telegramClient.DidNotReceive().IsAuthorized();
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSessionHasNoAuthorizedUser_ReturnsNotAuthorized()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        telegramClient.IsAuthorized().Returns(false);
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
        await telegramClient.DidNotReceive().GetDialogFiltersAsync();
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSessionFileIsLocked_ReturnsSessionUnavailableAndLogsReason()
    {
        // Arrange
        // The real wrapper opens the file, so the test also checks the exception of the Telegram library. No connection is made.
        var sessionPath = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}.session");
        using FileStream lockedSession = new(
            sessionPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
        TelegramClientOptions options = new() { ApiId = "12345", ApiHash = "0123456789abcdef0123456789abcdef", MaxParallelSearches = 1 };
        using TelegramClientWrapper telegramClient = new(options, sessionPath);
        ILogger<MessageSearchService> logger = Substitute.For<ILogger<MessageSearchService>>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        using MessageSearchService service = CreateService(telegramClient, logger: logger);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.SessionUnavailable, result.Status);
        var logArguments = logger.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).GetArguments();
        Assert.AreEqual(LogLevel.Warning, logArguments[0]);
        Assert.AreEqual("SessionFileUnavailable", ((EventId)logArguments[1]!).Name);
        Assert.IsInstanceOfType<IOException>(logArguments[3]);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSessionFileCannotBeAccessed_ReturnsSessionUnavailable()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        telegramClient.IsAuthorized().Returns(_ => throw new UnauthorizedAccessException());
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.SessionUnavailable, result.Status);
        await telegramClient.DidNotReceive().ConnectAsync();
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenConnectReturnsUnauthorized_ReturnsNotAuthorized()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, new InputPeerChannel(FirstChannelId, 0)));
        telegramClient.ConnectAsync().Returns(Task.FromException(new RpcException(401, "AUTH_KEY_UNREGISTERED", 0)));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
        await telegramClient.DidNotReceive().GetDialogFiltersAsync();
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatSearchReturnsUnauthorized_ReturnsNotAuthorized()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new RpcException(401, "AUTH_KEY_UNREGISTERED", 0)));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
        Assert.IsNull(result.Page);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenGetDialogFiltersFailsWithRpcError_ReturnsTelegramError()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient();
        telegramClient
            .GetDialogFiltersAsync()
            .Returns(Task.FromException<Messages_DialogFilters>(new RpcException(500, "INTERNAL_SERVER_ERROR", 0)));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.TelegramError, result.Status);
        Assert.AreEqual(0, CountSearchRequests(telegramClient));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenGetDialogFiltersFailsWithWTelegramError_ReturnsTelegramError()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient();
        telegramClient
            .GetDialogFiltersAsync()
            .Returns(Task.FromException<Messages_DialogFilters>(new WTException("connection lost")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.TelegramError, result.Status);
        Assert.AreEqual(0, CountSearchRequests(telegramClient));
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(SocketException))]
    [DataRow(typeof(HttpRequestException))]
    [DataRow(typeof(TimeoutException))]
    [DataRow(typeof(TaskCanceledException))]
    public async Task SearchInFolderAsync_WhenConnectionFailsWithNetworkError_ReturnsTelegramError(Type exceptionType)
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        var networkError = (Exception)Activator.CreateInstance(exceptionType)!;
        telegramClient.ConnectAsync().Returns(Task.FromException(networkError));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.TelegramError, result.Status);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenEveryChatSearchFails_ReturnsTelegramError()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            CreateFolder(FolderTitle, new InputPeerChannel(FirstChannelId, 0), new InputPeerChannel(SecondChannelId, 0)));
        telegramClient
            .SearchMessagesAsync(Arg.Any<InputPeer>(), "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new IOException()));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.TelegramError, result.Status);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenOnlyChatFailsAfterFirstKeyword_ReturnsFoundMessagesAndSkipsOtherKeywords()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        telegramClient
            .SearchMessagesAsync(channel, "beta", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new RpcException(420, "FLOOD_WAIT_X", 300)));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(["alpha", "beta", "gamma"]), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(1, result.Page!.TotalFound);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, "flood wait"), result.Page.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            channel, "gamma", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatSearchHitsFloodWait_ReportsFloodWaitWarning()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        InputPeerChannel workingChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel, workingChannel));
        SetUpSearch(telegramClient, workingChannel, "alpha", CreateSearchResponse(SecondChannelId));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new RpcException(420, "FLOOD_WAIT_X", 300)));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, "flood wait"), result.Page!.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatSearchFailsWithRpcError_ReportsRpcMessage()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        InputPeerChannel workingChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel, workingChannel));
        SetUpSearch(telegramClient, workingChannel, "alpha", CreateSearchResponse(SecondChannelId));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new RpcException(400, "CHANNEL_PRIVATE", 0)));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, "CHANNEL_PRIVATE"), result.Page!.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(SocketException))]
    [DataRow(typeof(HttpRequestException))]
    [DataRow(typeof(TimeoutException))]
    [DataRow(typeof(TaskCanceledException))]
    public async Task SearchInFolderAsync_WhenChatSearchFailsWithNetworkError_ReportsWarning(Type exceptionType)
    {
        // Arrange
        InputPeerChannel failingChannel = new(FirstChannelId, 0);
        InputPeerChannel workingChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, failingChannel, workingChannel));
        var networkError = (Exception)Activator.CreateInstance(exceptionType)!;
        telegramClient
            .SearchMessagesAsync(failingChannel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(networkError));
        SetUpSearch(
            telegramClient,
            workingChannel,
            "alpha",
            CreateSearchResponse(SecondChannelId, CreateMessage(1, SecondChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(1, result.Page!.TotalFound);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, exceptionType.Name), result.Page.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatSearchThrowsUnexpectedException_ReportsWarningWithChatId()
    {
        // Arrange
        InputPeerChannel failingChannel = new(FirstChannelId, 0);
        InputPeerChannel workingChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, failingChannel, workingChannel));
        telegramClient
            .SearchMessagesAsync(failingChannel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new InvalidOperationException("unexpected")));
        SetUpSearch(
            telegramClient,
            workingChannel,
            "alpha",
            CreateSearchResponse(SecondChannelId, CreateMessage(1, SecondChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(1, result.Page!.TotalFound);
        Assert.AreEqual(
            CreateChatSearchFailedWarning(FirstChannelId, nameof(InvalidOperationException)),
            result.Page.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task GetPageAsync_WhenSearchIsStored_ReturnsNextPageWithoutTelegramRequests()
    {
        // Arrange
        string[] secondPageLink = ["https://t.me/channel10/1"];
        string[] firstPageLink = ["https://t.me/channel10/2"];
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(2, FirstChannelId, MessageDate, "alpha two"),
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-1), "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult firstPage = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, pageSize: 1),
            CancellationToken.None);
        telegramClient.ClearReceivedCalls();

        // Act
        FolderSearchResult secondPage = await service.GetPageAsync(firstPage.Page!.SearchId, 1, CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(firstPageLink, GetLinks(firstPage));
        CollectionAssert.AreEqual(secondPageLink, GetLinks(secondPage));
        Assert.AreEqual(2, secondPage.Page!.TotalFound);
        Assert.AreEqual(0, telegramClient.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task GetPageAsync_WhenSecondAndThirdPagesAreRequested_ReturnsStoredMessages()
    {
        // Arrange
        string[] firstPageLinks = ["https://t.me/channel10/5", "https://t.me/channel10/4"];
        string[] secondPageLinks = ["https://t.me/channel10/3", "https://t.me/channel10/2"];
        string[] thirdPageLinks = ["https://t.me/channel10/1"];
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(5, FirstChannelId, MessageDate, "alpha five"),
                CreateMessage(4, FirstChannelId, MessageDate.AddHours(-1), "alpha four"),
                CreateMessage(3, FirstChannelId, MessageDate.AddHours(-2), "alpha three"),
                CreateMessage(2, FirstChannelId, MessageDate.AddHours(-3), "alpha two"),
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-4), "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult firstPage = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, pageSize: 2),
            CancellationToken.None);
        var searchId = firstPage.Page!.SearchId;
        telegramClient.ClearReceivedCalls();

        // Act
        FolderSearchResult secondPage = await service.GetPageAsync(searchId, 2, CancellationToken.None);
        FolderSearchResult thirdPage = await service.GetPageAsync(searchId, 4, CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(firstPageLinks, GetLinks(firstPage));
        CollectionAssert.AreEqual(secondPageLinks, GetLinks(secondPage));
        CollectionAssert.AreEqual(thirdPageLinks, GetLinks(thirdPage));
        Assert.AreEqual(2, secondPage.Page!.Offset);
        Assert.AreEqual(4, thirdPage.Page!.Offset);
        Assert.AreEqual(5, secondPage.Page.TotalFound);
        Assert.AreEqual(5, thirdPage.Page.TotalFound);
        Assert.AreEqual(searchId, thirdPage.Page.SearchId);
        Assert.AreEqual(0, telegramClient.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task GetPageAsync_WhenOffsetIsBeyondLastMessage_ReturnsCursorOutOfRange()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult firstPage = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Act
        FolderSearchResult result = await service.GetPageAsync(firstPage.Page!.SearchId, firstPage.Page.TotalFound, CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.CursorOutOfRange, result.Status);
        Assert.IsNull(result.Page);
    }

    [TestMethod]
    public async Task GetPageAsync_WhenNothingIsFoundAndOffsetIsZero_ReturnsEmptyPage()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult firstPage = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Act
        FolderSearchResult page = await service.GetPageAsync(firstPage.Page!.SearchId, 0, CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, page.Status);
        Assert.AreEqual(0, page.Page!.TotalFound);
    }

    [TestMethod]
    public async Task GetPageAsync_WhenSearchIsUnknown_ReturnsCursorExpired()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.GetPageAsync("unknown", 0, CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.CursorExpired, result.Status);
        Assert.AreEqual(0, telegramClient.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSearchesRunConcurrently_LimitsParallelTelegramSearches()
    {
        // Arrange
        const int maxParallelSearches = 2;
        Lock counterLock = new();
        var searchesInFlight = 0;
        var maxSearchesInFlight = 0;
        TaskCompletionSource limitReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseSearches = new(TaskCreationOptions.RunContinuationsAsynchronously);
        InputPeerChannel[] channels = [.. Enumerable.Range(1, 3).Select(channelId => new InputPeerChannel(channelId, 0))];
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channels));
        telegramClient
            .SearchMessagesAsync(Arg.Any<InputPeer>(), Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => TrackSearchAsync());
        using MessageSearchService service = CreateService(telegramClient, maxParallelSearches);

        // Act
        Task<FolderSearchResult> firstSearch = service.SearchInFolderAsync(CreateRequest(["alpha"]), CancellationToken.None);
        Task<FolderSearchResult> secondSearch = service.SearchInFolderAsync(CreateRequest(["beta"]), CancellationToken.None);
        await limitReached.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        var searchesInFlightAtLimit = GetSearchesInFlight();
        releaseSearches.SetResult();
        FolderSearchResult[] results = await Task.WhenAll(firstSearch, secondSearch).WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.AreEqual(maxParallelSearches, searchesInFlightAtLimit);
        Assert.AreEqual(maxParallelSearches, maxSearchesInFlight);
        Assert.IsTrue(results.All(result => result.Status == FolderSearchStatus.Success));
        Assert.AreEqual(6, telegramClient.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ITelegramClientWrapper.SearchMessagesAsync)));

        async Task<Messages_MessagesBase> TrackSearchAsync()
        {
            lock (counterLock)
            {
                searchesInFlight++;
                maxSearchesInFlight = Math.Max(maxSearchesInFlight, searchesInFlight);
                if (searchesInFlight == maxParallelSearches)
                {
                    limitReached.TrySetResult();
                }
            }

            await releaseSearches.Task;
            lock (counterLock)
            {
                searchesInFlight--;
            }

            return CreateSearchResponse(FirstChannelId);
        }

        int GetSearchesInFlight()
        {
            lock (counterLock)
            {
                return searchesInFlight;
            }
        }
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSearchesRunConcurrently_KeepsResultsIndependent()
    {
        // Arrange
        string[] alphaLinks = ["https://t.me/channel10/1"];
        string[] betaLinks = ["https://t.me/channel10/2"];
        TaskCompletionSource bothSearchesStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedSearches = 0;
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => WaitForBothSearchesAsync(CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        telegramClient
            .SearchMessagesAsync(channel, "beta", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => WaitForBothSearchesAsync(CreateMessage(2, FirstChannelId, MessageDate, "beta")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult[] results = await Task.WhenAll(
            service.SearchInFolderAsync(CreateRequest(["alpha"]), CancellationToken.None),
            service.SearchInFolderAsync(CreateRequest(["beta"]), CancellationToken.None))
            .WaitAsync(TimeSpan.FromSeconds(5));
        FolderSearchResult[] storedPages = await Task.WhenAll(
            service.GetPageAsync(results[0].Page!.SearchId, 0, CancellationToken.None),
            service.GetPageAsync(results[1].Page!.SearchId, 0, CancellationToken.None));

        // Assert
        Assert.AreNotEqual(results[0].Page!.SearchId, results[1].Page!.SearchId);
        CollectionAssert.AreEqual(alphaLinks, GetLinks(results[0]));
        CollectionAssert.AreEqual(betaLinks, GetLinks(results[1]));
        CollectionAssert.AreEqual(alphaLinks, GetLinks(storedPages[0]));
        CollectionAssert.AreEqual(betaLinks, GetLinks(storedPages[1]));

        async Task<Messages_MessagesBase> WaitForBothSearchesAsync(Message message)
        {
            if (Interlocked.Increment(ref startedSearches) == 2)
            {
                bothSearchesStarted.TrySetResult();
            }

            await bothSearchesStarted.Task;
            return CreateSearchResponse(FirstChannelId, message);
        }
    }

    [TestMethod]
    public async Task GetPageAsync_WhenRequestsRunConcurrently_ReturnsSamePages()
    {
        // Arrange
        string[] firstPageLinks = ["https://t.me/channel10/3", "https://t.me/channel10/2"];
        string[] secondPageLinks = ["https://t.me/channel10/1"];
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(
                FirstChannelId,
                CreateMessage(3, FirstChannelId, MessageDate, "alpha three"),
                CreateMessage(2, FirstChannelId, MessageDate.AddHours(-1), "alpha two"),
                CreateMessage(1, FirstChannelId, MessageDate.AddHours(-2), "alpha one")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult search = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, pageSize: 2),
            CancellationToken.None);
        var searchId = search.Page!.SearchId;

        // Act
        FolderSearchResult[] pages = await Task.WhenAll(Enumerable.Range(0, 50).Select(requestIndex =>
            Task.Run(() => service.GetPageAsync(searchId, (requestIndex % 2) * 2, CancellationToken.None))));

        // Assert
        for (var requestIndex = 0; requestIndex < pages.Length; requestIndex++)
        {
            var expectedLinks = requestIndex % 2 == 0 ? firstPageLinks : secondPageLinks;
            CollectionAssert.AreEqual(expectedLinks, GetLinks(pages[requestIndex]));
        }
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenTelegramPageIsNotFull_RequestsSinglePage()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearchPage(telegramClient, channel, 0, CreateMessagePage(300, 30));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 1000),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(30, result.Page!.TotalFound);
        Assert.AreEqual(1, CountSearchRequests(telegramClient));
        await telegramClient.Received(1).SearchMessagesAsync(
            channel,
            "alpha",
            Arg.Any<DateTime>(),
            Arg.Any<DateTime>(),
            0,
            TelegramSearchPageSize);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenTelegramPagesAreFull_LoadsNextPagesFromOldestMessageId()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearchPage(telegramClient, channel, 0, CreateMessagePage(300, TelegramSearchPageSize));
        SetUpSearchPage(telegramClient, channel, 201, CreateMessagePage(200, TelegramSearchPageSize));
        SetUpSearchPage(telegramClient, channel, 101, CreateMessagePage(100, 5));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 1000),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(205, result.Page!.TotalFound);
        Assert.AreEqual("https://t.me/channel10/300", result.Page.Messages[0].Link);
        Assert.IsTrue(result.Page.Complete);
        Assert.AreEqual(3, CountSearchRequests(telegramClient));
        await telegramClient.Received(1).SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), 0, TelegramSearchPageSize);
        await telegramClient.Received(1).SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), 201, TelegramSearchPageSize);
        await telegramClient.Received(1).SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), 101, TelegramSearchPageSize);
    }

    [TestMethod]
    [DataRow(-1, 1)]
    [DataRow(0, 2)]
    public async Task SearchInFolderAsync_WhenFullTelegramPageEndsNearPeriodStart_LoadsNextPageOnlyIfPeriodIsNotPassed(
        int secondsFromPeriodStart,
        int expectedRequestCount)
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Message oldestMessage = CreateMessage(201, FirstChannelId, PeriodStart.AddSeconds(secondsFromPeriodStart), "alpha 201");
        SetUpSearchPage(telegramClient, channel, 0, [.. CreateMessagePage(300, TelegramSearchPageSize - 1), oldestMessage]);
        SetUpSearchPage(telegramClient, channel, 201, []);
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 1000),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(expectedRequestCount, CountSearchRequests(telegramClient));
        Assert.AreEqual(secondsFromPeriodStart < 0 ? TelegramSearchPageSize - 1 : TelegramSearchPageSize, result.Page!.TotalFound);
        Assert.IsTrue(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenOffsetDoesNotAdvance_StopsTelegramPaging()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearchPage(telegramClient, channel, 0, CreateMessagePage(300, TelegramSearchPageSize));
        SetUpSearchPage(telegramClient, channel, 201, CreateMessagePage(300, TelegramSearchPageSize));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service
            .SearchInFolderAsync(CreateRequest(SingleKeyword, maxMatches: 1000), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.AreEqual(TelegramSearchPageSize, result.Page!.TotalFound);
        Assert.AreEqual(2, CountSearchRequests(telegramClient));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMaxMatchesExceeded_StopsTelegramPaging()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearchPage(telegramClient, channel, 0, CreateMessagePage(300, TelegramSearchPageSize));
        SetUpSearchPage(telegramClient, channel, 201, CreateMessagePage(200, TelegramSearchPageSize));
        SetUpSearchPage(telegramClient, channel, 101, CreateMessagePage(100, TelegramSearchPageSize));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 150),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(150, result.Page!.TotalFound);
        Assert.AreEqual("https://t.me/channel10/300", result.Page.Messages[0].Link);
        Assert.IsTrue(result.Page.Truncated);
        Assert.IsFalse(result.Page.Complete);
        Assert.AreEqual(2, CountSearchRequests(telegramClient));
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            channel,
            "alpha",
            Arg.Any<DateTime>(),
            Arg.Any<DateTime>(),
            Arg.Is(101),
            Arg.Any<int>());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenNextTelegramPageFails_KeepsLoadedPages()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearchPage(telegramClient, channel, 0, CreateMessagePage(300, TelegramSearchPageSize));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Is(201), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new WTException("search failed")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 1000),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(TelegramSearchPageSize, result.Page!.TotalFound);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, nameof(WTException)), result.Page.Warnings.Single());
        Assert.IsFalse(result.Page.Complete);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenCancelledBetweenTelegramPages_ThrowsOperationCanceledAndStopsPaging()
    {
        // Arrange
        TaskCompletionSource firstPageRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirstPage = new(TaskCreationOptions.RunContinuationsAsynchronously);
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Is(0), Arg.Any<int>())
            .Returns(_ => WaitForReleaseAsync());
        SetUpSearchPage(telegramClient, channel, 201, CreateMessagePage(200, TelegramSearchPageSize));
        using MessageSearchService service = CreateService(telegramClient);
        using CancellationTokenSource cancellation = new();

        // Act
        Task<FolderSearchResult> search = service.SearchInFolderAsync(
            CreateRequest(SingleKeyword, maxMatches: 1000),
            cancellation.Token);
        await firstPageRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cancellation.CancelAsync();
        releaseFirstPage.SetResult();

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => search.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(1, CountSearchRequests(telegramClient));

        async Task<Messages_MessagesBase> WaitForReleaseAsync()
        {
            firstPageRequested.TrySetResult();
            await releaseFirstPage.Task;
            return CreateSearchResponse(FirstChannelId, CreateMessagePage(300, TelegramSearchPageSize));
        }
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenFolderHasMoreChatsThanParallelLimit_LimitsParallelTelegramSearches()
    {
        // Arrange
        const int maxParallelSearches = 2;
        const int channelCount = 5;
        Lock counterLock = new();
        var searchesInFlight = 0;
        var maxSearchesInFlight = 0;
        TaskCompletionSource limitReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseSearches = new(TaskCreationOptions.RunContinuationsAsynchronously);
        InputPeerChannel[] channels = [.. Enumerable.Range(1, channelCount).Select(channelId => new InputPeerChannel(channelId, 0))];
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channels));
        telegramClient
            .SearchMessagesAsync(Arg.Any<InputPeer>(), Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => TrackSearchAsync());
        using MessageSearchService service = CreateService(telegramClient, maxParallelSearches);

        // Act
        Task<FolderSearchResult> search = service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);
        await limitReached.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        var searchesInFlightAtLimit = GetSearchesInFlight();
        releaseSearches.SetResult();
        FolderSearchResult result = await search.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.AreEqual(maxParallelSearches, searchesInFlightAtLimit);
        Assert.AreEqual(maxParallelSearches, maxSearchesInFlight);
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(channelCount, CountSearchRequests(telegramClient));

        async Task<Messages_MessagesBase> TrackSearchAsync()
        {
            lock (counterLock)
            {
                searchesInFlight++;
                maxSearchesInFlight = Math.Max(maxSearchesInFlight, searchesInFlight);
                if (searchesInFlight == maxParallelSearches)
                {
                    limitReached.TrySetResult();
                }
            }

            await releaseSearches.Task;
            lock (counterLock)
            {
                searchesInFlight--;
            }

            return CreateSearchResponse(FirstChannelId);
        }

        int GetSearchesInFlight()
        {
            lock (counterLock)
            {
                return searchesInFlight;
            }
        }
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenTokenIsAlreadyCancelled_ThrowsOperationCanceledWithoutTelegramRequests()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, new InputPeerChannel(FirstChannelId, 0)));
        using MessageSearchService service = CreateService(telegramClient);
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => service.SearchInFolderAsync(CreateRequest(SingleKeyword), cancellation.Token));
        await telegramClient.DidNotReceive().ConnectAsync();
        await telegramClient.DidNotReceive().GetDialogFiltersAsync();
        Assert.AreEqual(0, CountSearchRequests(telegramClient));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenCancelledWhileChatWaitsForParallelSlot_ThrowsOperationCanceledAndSkipsWaitingChat()
    {
        // Arrange
        TaskCompletionSource firstChatSearchStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirstChatSearch = new(TaskCreationOptions.RunContinuationsAsynchronously);
        InputPeerChannel firstChannel = new(FirstChannelId, 0);
        InputPeerChannel secondChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, firstChannel, secondChannel));
        telegramClient
            .SearchMessagesAsync(firstChannel, Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => WaitForReleaseAsync());
        using MessageSearchService service = CreateService(telegramClient, maxParallelSearches: 1);
        using CancellationTokenSource cancellation = new();

        // Act
        Task<FolderSearchResult> search = service.SearchInFolderAsync(CreateRequest(SingleKeyword), cancellation.Token);
        await firstChatSearchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cancellation.CancelAsync();
        releaseFirstChatSearch.SetResult();

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => search.WaitAsync(TimeSpan.FromSeconds(5)));
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            secondChannel, Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>());

        async Task<Messages_MessagesBase> WaitForReleaseAsync()
        {
            firstChatSearchStarted.TrySetResult();
            await releaseFirstChatSearch.Task;
            return CreateSearchResponse(FirstChannelId);
        }
    }

    [TestMethod]
    public async Task GetPageAsync_WhenTokenIsCancelled_ThrowsOperationCanceled()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchResult firstPage = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => service.GetPageAsync(firstPage.Page!.SearchId, 0, cancellation.Token));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenWaitingSearchIsCancelled_CompletesRunningSearch()
    {
        // Arrange
        string[] runningSearchLinks = ["https://t.me/channel10/2"];
        TaskCompletionSource runningSearchStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseRunningSearch = new(TaskCreationOptions.RunContinuationsAsynchronously);
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        telegramClient
            .SearchMessagesAsync(channel, "beta", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => WaitForReleaseAsync());
        using MessageSearchService service = CreateService(telegramClient, maxParallelSearches: 1);
        using CancellationTokenSource cancellation = new();

        // Act
        Task<FolderSearchResult> runningSearch = service.SearchInFolderAsync(CreateRequest(["beta"]), CancellationToken.None);
        await runningSearchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task<FolderSearchResult> waitingSearch = service.SearchInFolderAsync(CreateRequest(["alpha"]), cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => waitingSearch.WaitAsync(TimeSpan.FromSeconds(5)));
        var runningSearchCompletedBeforeRelease = runningSearch.IsCompleted;
        releaseRunningSearch.SetResult();
        FolderSearchResult runningResult = await runningSearch.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.IsFalse(runningSearchCompletedBeforeRelease);
        Assert.AreEqual(FolderSearchStatus.Success, runningResult.Status);
        CollectionAssert.AreEqual(runningSearchLinks, GetLinks(runningResult));
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>());

        async Task<Messages_MessagesBase> WaitForReleaseAsync()
        {
            runningSearchStarted.TrySetResult();
            await releaseRunningSearch.Task;
            return CreateSearchResponse(FirstChannelId, CreateMessage(2, FirstChannelId, MessageDate, "beta"));
        }
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenWaitingSearchIsCancelled_KeepsParallelLimitForNextSearches()
    {
        // Arrange
        const int maxParallelSearches = 1;
        Lock counterLock = new();
        var searchesInFlight = 0;
        var maxSearchesInFlight = 0;
        TaskCompletionSource firstSearchStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseSearches = new(TaskCreationOptions.RunContinuationsAsynchronously);
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        telegramClient
            .SearchMessagesAsync(channel, Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(_ => TrackSearchAsync());
        using MessageSearchService service = CreateService(telegramClient, maxParallelSearches);
        using CancellationTokenSource cancellation = new();

        // Act
        Task<FolderSearchResult> firstSearch = service.SearchInFolderAsync(CreateRequest(["alpha"]), CancellationToken.None);
        await firstSearchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task<FolderSearchResult> cancelledSearch = service.SearchInFolderAsync(CreateRequest(["beta"]), cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelledSearch.WaitAsync(TimeSpan.FromSeconds(5)));
        Task<FolderSearchResult> secondSearch = service.SearchInFolderAsync(CreateRequest(["gamma"]), CancellationToken.None);
        Task<FolderSearchResult> thirdSearch = service.SearchInFolderAsync(CreateRequest(["delta"]), CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        var searchesInFlightWhileBlocked = GetSearchesInFlight();
        releaseSearches.SetResult();
        FolderSearchResult[] results = await Task.WhenAll(firstSearch, secondSearch, thirdSearch).WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.AreEqual(maxParallelSearches, searchesInFlightWhileBlocked);
        Assert.AreEqual(maxParallelSearches, maxSearchesInFlight);
        Assert.IsTrue(results.All(result => result.Status == FolderSearchStatus.Success));
        Assert.AreEqual(3, CountSearchRequests(telegramClient));
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            channel, "beta", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>());

        async Task<Messages_MessagesBase> TrackSearchAsync()
        {
            lock (counterLock)
            {
                searchesInFlight++;
                maxSearchesInFlight = Math.Max(maxSearchesInFlight, searchesInFlight);
            }

            firstSearchStarted.TrySetResult();
            await releaseSearches.Task;
            lock (counterLock)
            {
                searchesInFlight--;
            }

            return CreateSearchResponse(FirstChannelId);
        }

        int GetSearchesInFlight()
        {
            lock (counterLock)
            {
                return searchesInFlight;
            }
        }
    }

    [TestMethod]
    [DataRow(5, 7, 5)]
    [DataRow(0, 7, 7)]
    public async Task SearchInFolderAsync_WhenMessageIsInForumTopic_ReturnsLinkWithTopicId(
        int replyToTopId,
        int replyToMessageId,
        int expectedTopicId)
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Message topicMessage = CreateMessage(1, FirstChannelId, MessageDate, "alpha");
        topicMessage.reply_to = new MessageReplyHeader
        {
            flags = MessageReplyHeader.Flags.forum_topic | MessageReplyHeader.Flags.has_reply_to_msg_id,
            reply_to_msg_id = replyToMessageId,
            reply_to_top_id = replyToTopId,
        };
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId, topicMessage));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual($"https://t.me/channel10/{expectedTopicId}/1", GetLinks(result).Single());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenReplyIsNotInForumTopic_ReturnsLinkWithoutTopicId()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Message replyMessage = CreateMessage(1, FirstChannelId, MessageDate, "alpha");
        replyMessage.reply_to = new MessageReplyHeader
        {
            flags = MessageReplyHeader.Flags.has_reply_to_msg_id,
            reply_to_msg_id = 7,
        };
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId, replyMessage));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChannelHasNoUsername_ReturnsPrivateChannelLink()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Messages_Messages response = CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha"));
        response.chats[FirstChannelId] = new Channel { id = FirstChannelId, title = "Private chat" };
        SetUpSearch(telegramClient, channel, "alpha", response);
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual("https://t.me/c/10/1", GetLinks(result).Single());
        Assert.AreEqual("Private chat", result.Page!.Messages.Single().ChatTitle);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMessageHasOnlyMedia_DropsIt()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Message mediaMessage = CreateMessage(2, FirstChannelId, MessageDate, string.Empty);
        mediaMessage.media = new MessageMediaPhoto();
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, mediaMessage, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMessageHasNoTextButHasWebPageLink_ReturnsIt()
    {
        // Arrange
        string[] webPageLinks = ["https://example.com/article"];
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Message webPageMessage = CreateMessage(1, FirstChannelId, MessageDate, string.Empty);
        webPageMessage.media = new MessageMediaWebPage { webpage = new WebPage { url = webPageLinks[0] } };
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId, webPageMessage));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        FoundMessage foundMessage = result.Page!.Messages.Single();
        Assert.AreEqual(string.Empty, foundMessage.Text);
        CollectionAssert.AreEqual(webPageLinks, foundMessage.Links.ToArray());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenMatchModeIsAllAndMessageHasNoText_DropsIt()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        Message messageWithoutText = new()
        {
            id = 1,
            peer_id = new PeerChannel { channel_id = FirstChannelId },
            date = MessageDate.UtcDateTime,
            message = null,
            media = new MessageMediaWebPage { webpage = new WebPage { url = "https://example.com/article" } },
        };
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId, messageWithoutText));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(
            CreateRequest(["alpha", "beta"], MatchMode.All),
            CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        Assert.AreEqual(0, result.Page!.TotalFound);
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenChatSearchFails_LogsWarning()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        telegramClient
            .SearchMessagesAsync(channel, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(Task.FromException<Messages_MessagesBase>(new WTException("search failed")));
        ILogger<MessageSearchService> logger = Substitute.For<ILogger<MessageSearchService>>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        using MessageSearchService service = CreateService(telegramClient, logger: logger);

        // Act
        await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        var logArguments = logger.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).GetArguments();
        Assert.AreEqual(LogLevel.Warning, logArguments[0]);
        Assert.AreEqual("ChatSearchFailed", ((EventId)logArguments[1]!).Name);
        Assert.AreEqual(CreateChatSearchFailedWarning(FirstChannelId, nameof(WTException)), logArguments[2]!.ToString());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenSeveralFoldersHaveSameTitle_UsesFirstFolderAndLogsWarning()
    {
        // Arrange
        InputPeerChannel firstFolderChannel = new(FirstChannelId, 0);
        InputPeerChannel secondFolderChannel = new(SecondChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(
            CreateFolder(FolderTitle, firstFolderChannel),
            CreateFolder($" {FolderTitle.ToUpperInvariant()} ", secondFolderChannel));
        SetUpSearch(
            telegramClient,
            firstFolderChannel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        ILogger<MessageSearchService> logger = Substitute.For<ILogger<MessageSearchService>>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        using MessageSearchService service = CreateService(telegramClient, logger: logger);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
        await telegramClient.DidNotReceive().SearchMessagesAsync(
            secondFolderChannel, Arg.Any<string>(), Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>());
        Assert.AreEqual(1, logger.ReceivedCalls().Count(call =>
            call.GetMethodInfo().Name == nameof(ILogger.Log) &&
            (LogLevel)call.GetArguments()[0]! == LogLevel.Warning &&
            ((EventId)call.GetArguments()[1]!).Name == "MultipleFoldersFound"));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenFolderListContainsDefaultFolder_FindsRequestedFolder()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(null!, CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        Assert.AreEqual(FolderSearchStatus.Success, result.Status);
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenPeriodIsRegular_WidensTelegramDateBoundsByOneSecond()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(telegramClient, channel, "alpha", CreateSearchResponse(FirstChannelId));
        using MessageSearchService service = CreateService(telegramClient);

        // Act
        await service.SearchInFolderAsync(CreateRequest(SingleKeyword), CancellationToken.None);

        // Assert
        await telegramClient.Received(1).SearchMessagesAsync(
            channel,
            "alpha",
            PeriodStart.UtcDateTime.AddSeconds(-1),
            PeriodEnd.UtcDateTime.AddSeconds(1),
            Arg.Any<int>(),
            Arg.Any<int>());
    }

    [TestMethod]
    public async Task SearchInFolderAsync_WhenPeriodExceedsTelegramDateRange_ClampsTelegramDateBounds()
    {
        // Arrange
        InputPeerChannel channel = new(FirstChannelId, 0);
        ITelegramClientWrapper telegramClient = CreateTelegramClient(CreateFolder(FolderTitle, channel));
        SetUpSearch(
            telegramClient,
            channel,
            "alpha",
            CreateSearchResponse(FirstChannelId, CreateMessage(1, FirstChannelId, MessageDate, "alpha")));
        using MessageSearchService service = CreateService(telegramClient);
        FolderSearchRequest request = new(
            FolderTitle,
            SingleKeyword,
            MatchMode.Any,
            new DateTimeOffset(1960, 1, 1, 0, 0, 0, TimeSpan.Zero),
            DateTimeOffset.MaxValue,
            20,
            100);

        // Act
        FolderSearchResult result = await service.SearchInFolderAsync(request, CancellationToken.None);

        // Assert
        CollectionAssert.AreEqual(SingleMessageLink, GetLinks(result));
        await telegramClient.Received(1).SearchMessagesAsync(
            channel,
            "alpha",
            DateTime.UnixEpoch,
            DateTime.MaxValue,
            Arg.Any<int>(),
            Arg.Any<int>());
    }

    [TestMethod]
    public void Dispose_WhenCalled_DoesNotDisposeTelegramClient()
    {
        // Arrange
        ITelegramClientWrapper telegramClient = CreateTelegramClient();
        MessageSearchService service = CreateService(telegramClient);

        // Act
        service.Dispose();

        // Assert
        telegramClient.DidNotReceive().Dispose();
    }

    private static MessageSearchService CreateService(
        ITelegramClientWrapper telegramClient,
        int maxParallelSearches = 4,
        ILogger<MessageSearchService>? logger = null) =>
        new(
            new TelegramClientOptions { MaxParallelSearches = maxParallelSearches },
            logger ?? NullLogger<MessageSearchService>.Instance,
            telegramClient);

    private static ITelegramClientWrapper CreateTelegramClient(params DialogFilterBase[] folders)
    {
        ITelegramClientWrapper telegramClient = Substitute.For<ITelegramClientWrapper>();
        telegramClient.IsAuthorized().Returns(true);
        telegramClient.GetDialogFiltersAsync().Returns(new Messages_DialogFilters { filters = folders });
        return telegramClient;
    }

    private static void SetUpSearch(
        ITelegramClientWrapper telegramClient,
        InputPeer peer,
        string query,
        Messages_MessagesBase response)
    {
        telegramClient
            .SearchMessagesAsync(peer, query, Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<int>())
            .Returns(response);
    }

    private static void SetUpSearchPage(
        ITelegramClientWrapper telegramClient,
        InputPeer peer,
        int offsetId,
        Message[] messages)
    {
        telegramClient
            .SearchMessagesAsync(peer, "alpha", Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Is(offsetId), Arg.Any<int>())
            .Returns(CreateSearchResponse(FirstChannelId, messages));
    }

    private static Message[] CreateMessagePage(int newestMessageId, int messageCount) =>
    [
        .. Enumerable.Range(newestMessageId - messageCount + 1, messageCount)
            .Reverse()
            .Select(messageId => CreateMessage(
                messageId,
                FirstChannelId,
                MessageDate.AddMinutes(messageId - 300),
                $"alpha {messageId}")),
    ];

    private static int CountSearchRequests(ITelegramClientWrapper telegramClient) =>
        telegramClient.ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(ITelegramClientWrapper.SearchMessagesAsync));

    private static FolderSearchRequest CreateRequest(
        IReadOnlyList<string> keywords,
        MatchMode matchMode = MatchMode.Any,
        int pageSize = 20,
        int maxMatches = 100) =>
        new(FolderTitle, keywords, matchMode, PeriodStart, PeriodEnd, pageSize, maxMatches);

    private static DialogFilter CreateFolder(string title, params InputPeer[] peers) =>
        CreateFolderWithPinnedPeers(title, peers, []);

    private static DialogFilter CreateFolderWithPinnedPeers(string title, InputPeer[] includedPeers, InputPeer[] pinnedPeers) =>
        new()
        {
            title = new TextWithEntities { text = title, entities = [] },
            include_peers = includedPeers,
            pinned_peers = pinnedPeers,
            exclude_peers = [],
        };

    private static Messages_Messages CreateSearchResponse(long channelId, params Message[] messages) =>
        new()
        {
            messages = messages,
            chats = new Dictionary<long, ChatBase>
            {
                [channelId] = new Channel { id = channelId, title = $"Chat {channelId}", username = $"channel{channelId}" },
            },
            users = [],
        };

    private static Message CreateMessage(int messageId, long channelId, DateTimeOffset date, string text) =>
        new()
        {
            id = messageId,
            peer_id = new PeerChannel { channel_id = channelId },
            date = date.UtcDateTime,
            message = text,
        };

    private static string CreateChatSearchFailedWarning(long channelId, string error) =>
        $"Chat InputPeerChannel {channelId} skipped: Telegram search failed ({error}).";

    private static string[] GetLinks(FolderSearchResult result) =>
        [.. result.Page!.Messages.Select(message => message.Link)];
}
