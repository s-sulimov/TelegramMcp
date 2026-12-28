namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>The search tool: the found messages, the pages, the wrong arguments and the failures of Telegram.</summary>
[TestClass]
public sealed class SearchFolderMessagesTests
{
    private const string From = "2026-01-01T00:00:00Z";

    private static readonly DateTime MessageDate = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenMessageIsFound_WritesFullResponseToStandardOutput()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeMessage message = new(5, "alpha https://example.com/a", MessageDate) { UrlInText = "https://example.com/a" };
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10, message) { Username = "world_news", Title = "World News" }));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
        using var response = JsonDocument.Parse(run.StandardOutput.Split(Environment.NewLine).Last());
        JsonElement result = response.RootElement.GetProperty("result");
        string[] expectedLinks = ["https://example.com/a"];
        JsonElement expectedPage = JsonSerializer.SerializeToElement(new
        {
            totalFound = 1,
            page = new { offset = 0, returned = 1 },
            messages = new[]
            {
                new
                {
                    link = "https://t.me/world_news/5",
                    chat = "World News",
                    date = "2026-01-15T12:00:00Z",
                    text = "alpha https://example.com/a",
                    textTruncated = false,
                    links = expectedLinks,
                },
            },
            warnings = Array.Empty<string>(),
            skippedChats = Array.Empty<string>(),
            truncated = false,
            complete = true,
        });
        Assert.IsFalse(result.GetProperty("isError").GetBoolean());
        Assert.IsTrue(JsonElement.DeepEquals(expectedPage, result.GetProperty("structuredContent")), run.StandardOutput);
        JsonElement content = result.GetProperty("content").EnumerateArray().Single();
        Assert.AreEqual("text", content.GetProperty("type").GetString());
        using var contentText = JsonDocument.Parse(content.GetProperty("text").GetString()!);
        Assert.IsTrue(JsonElement.DeepEquals(expectedPage, contentText.RootElement), run.StandardOutput);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSearchSucceeds_CallsTelegramOnceInExpectedOrder()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10)));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        await server.SearchAsync(new { folder = "News", keywords, from = From, to = "2026-02-01T00:00:00Z" });
        CliRunResult run = await server.StopAsync();

        // Assert
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
        IReadOnlyList<MockCall> calls = cli.ReadMockCalls();
        string[] expectedMethods =
        [
            nameof(ITelegramClientWrapper.ValidateSettings),
            nameof(ITelegramClientWrapper.IsAuthorized),
            nameof(ITelegramClientWrapper.ConnectAsync),
            nameof(ITelegramClientWrapper.GetDialogFiltersAsync),
            nameof(ITelegramClientWrapper.SearchMessagesAsync),
            nameof(ITelegramClientWrapper.Dispose),
        ];
        CollectionAssert.AreEqual(expectedMethods, calls.Select(call => call.MethodName).ToArray());

        // Telegram excludes the bounds of the period, so the CLI requests one second more on each side.
        string[] expectedSearchArguments = ["alpha", "2025-12-31T23:59:59.0000000Z", "2026-02-01T00:00:01.0000000Z", "0", "100"];
        IReadOnlyList<string?> searchArguments = calls[4].Arguments;
        StringAssert.StartsWith(searchArguments[0], "InputPeerChannel ");
        StringAssert.Contains(searchArguments[0], "\"channel_id\":10");
        CollectionAssert.AreEqual(expectedSearchArguments, searchArguments.Skip(1).ToArray());
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenPeriodEndIsOmitted_SearchesUntilNow()
    {
        // Arrange
        string[] keywords = ["alpha"];
        DateTime now = DateTime.UtcNow;
        FakeChat chat = new(10, new FakeMessage(1, "alpha past", now.AddMinutes(-5)), new FakeMessage(2, "alpha future", now.AddHours(1)));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual("alpha past", result.ReadPage().Messages.Single().Text);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
        var requestedEnd = DateTime.Parse(
            cli.ReadMockCalls().Single(call => call.MethodName == nameof(ITelegramClientWrapper.SearchMessagesAsync)).Arguments[3]!,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind);
        Assert.IsTrue(requestedEnd > now && requestedEnd < now.AddMinutes(2), $"{requestedEnd:O} is not close to {now:O}.");
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenMessagesAreOnPeriodBounds_ReturnsOnlyMessagesWithinPeriod()
    {
        // Arrange
        string[] keywords = ["alpha"];
        DateTime from = new(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc);
        DateTime to = new(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc);
        FakeChat chat = new(
            10,
            new FakeMessage(1, "alpha", from.AddSeconds(-1)),
            new FakeMessage(2, "alpha", from),
            new FakeMessage(3, "alpha", to),
            new FakeMessage(4, "alpha", to.AddSeconds(1)));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(
            new { folder = "News", keywords, from = "2026-01-10T00:00:00Z", to = "2026-01-20T00:00:00Z" });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedLinks = ["https://t.me/channel10/3", "https://t.me/channel10/2"];
        CollectionAssert.AreEqual(expectedLinks, result.ReadPage().MessageLinks);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSeveralChatsHaveMatches_ReturnsMessagesFromNewestToOldest()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10, new FakeMessage(1, "alpha oldest", MessageDate.AddDays(-2)), new FakeMessage(2, "alpha newest", MessageDate)),
            new FakeChat(20, new FakeMessage(1, "alpha middle", MessageDate.AddDays(-1))));
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedTexts = ["alpha newest", "alpha middle", "alpha oldest"];
        string[] expectedChats = ["Chat 10", "Chat 20", "Chat 10"];
        SearchPage page = result.ReadPage();
        CollectionAssert.AreEqual(expectedTexts, page.Messages.Select(message => message.Text).ToArray());
        CollectionAssert.AreEqual(expectedChats, page.Messages.Select(message => message.Chat).ToArray());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenMessagesHaveSameDate_OrdersThemByLink()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10, new FakeMessage(1, "alpha", MessageDate)) { Username = "second" },
            new FakeChat(20, new FakeMessage(1, "alpha", MessageDate)) { Username = "first" });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedLinks = ["https://t.me/first/1", "https://t.me/second/1"];
        CollectionAssert.AreEqual(expectedLinks, result.ReadPage().MessageLinks);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenNothingIsFound_ReturnsEmptyCompletePage()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10, new FakeMessage(1, "beta", MessageDate))));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPage page = result.ReadPage();
        Assert.AreEqual(0, page.TotalFound);
        Assert.AreEqual(new SearchPagePosition(0, 0), page.Page);
        Assert.IsEmpty(page.Messages);
        Assert.IsTrue(page.Complete);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenTextIsNotAscii_PassesItUnchanged()
    {
        // Arrange
        string[] keywords = ["новости"];
        const string text = "Свежие «новости» 😀\nвторая строка \"в кавычках\"";
        const string title = "Канал новостей";
        FakeTelegramAccount account = new(new FakeFolder("Новости", new FakeChat(10, new FakeMessage(1, text, MessageDate)) { Title = title }));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "Новости", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPageMessage message = result.ReadPage().Messages.Single();
        Assert.AreEqual(text, message.Text);
        Assert.AreEqual(title, message.Chat);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenAnyKeywordMayMatch_SearchesEachKeywordAndReturnsMessageOnce()
    {
        // Arrange
        string[] keywords = [" alpha ", "beta"];
        string?[] matchModes = [null, "any", " ANY "];
        FakeChat chat = new(
            10,
            new FakeMessage(1, "alpha", MessageDate),
            new FakeMessage(2, "beta", MessageDate.AddMinutes(1)),
            new FakeMessage(3, "alpha beta", MessageDate.AddMinutes(2)),
            new FakeMessage(4, "gamma", MessageDate.AddMinutes(3)));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        List<SearchPage> pages = [];
        foreach (var matchMode in matchModes)
        {
            pages.Add((await server.SearchAsync(new { folder = "News", keywords, matchMode, from = From })).ReadPage());
        }

        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedTexts = ["alpha beta", "beta", "alpha"];
        string[] expectedQueries = ["alpha", "beta", "alpha", "beta", "alpha", "beta"];
        foreach (SearchPage page in pages)
        {
            Assert.AreEqual(3, page.TotalFound);
            CollectionAssert.AreEqual(expectedTexts, page.Messages.Select(message => message.Text).ToArray());
        }

        CollectionAssert.AreEqual(expectedQueries, ReadQueries(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), [.. matchModes.Select(_ => ServerLogRecords.SearchSucceeded)]);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenAllKeywordsMustMatch_SearchesLongestKeywordAndFiltersByOthers()
    {
        // Arrange
        string[] keywords = ["bot", "telegram"];
        FakeChat chat = new(
            10,
            new FakeMessage(1, "telegram only", MessageDate),
            new FakeMessage(2, "bot only", MessageDate),
            new FakeMessage(3, "BOTs in Telegram", MessageDate));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, matchMode = "all", from = From });
        CallToolResult resultOfUntrimmedMode = await server.SearchAsync(new { folder = "News", keywords, matchMode = " ALL ", from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedQueries = ["telegram", "telegram"];
        Assert.AreEqual("BOTs in Telegram", result.ReadPage().Messages.Single().Text);
        Assert.AreEqual("BOTs in Telegram", resultOfUntrimmedMode.ReadPage().Messages.Single().Text);
        CollectionAssert.AreEqual(expectedQueries, ReadQueries(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded, ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenTenKeywordsArePassed_SearchesAllOfThem()
    {
        // Arrange
        string[] keywords = [.. Enumerable.Range(1, 10).Select(number => $"word{number}")];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10)));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.IsTrue(result.ReadPage().Complete);
        CollectionAssert.AreEqual(keywords, ReadQueries(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenFolderNameDiffersInCaseAndSpaces_SearchesOnlyThatFolder()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(
            new FakeFolder("Work", new FakeChat(10, new FakeMessage(1, "alpha work", MessageDate))),
            new FakeFolder(" Daily News ", new FakeChat(20, new FakeMessage(1, "alpha news", MessageDate))));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "  daily NEWS", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual("alpha news", result.ReadPage().Messages.Single().Text);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSeveralFoldersHaveSameName_SearchesFirstAndLogsWarning()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(
            new FakeFolder("News", new FakeChat(10, new FakeMessage(1, "alpha first", MessageDate))),
            new FakeFolder("news", new FakeChat(20, new FakeMessage(1, "alpha second", MessageDate))));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual("alpha first", result.ReadPage().Messages.Single().Text);
        ServerRunAssert.IsCleanWithLog(
            run,
            cli.ReadLog(),
            "[WRN] MultipleFoldersFound Multiple Telegram folders have the name 'News'. Using the first one.",
            ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenFolderHasPinnedChats_SearchesThemToo()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10, new FakeMessage(1, "alpha added", MessageDate)),
            new FakeChat(20, new FakeMessage(1, "alpha pinned", MessageDate.AddDays(-1))) { IsPinned = true });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedTexts = ["alpha added", "alpha pinned"];
        CollectionAssert.AreEqual(expectedTexts, result.ReadPage().Messages.Select(message => message.Text).ToArray());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenChatIsBothAddedAndPinned_SearchesItOnce()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeChat chat = new(10, new FakeMessage(1, "alpha", MessageDate));
        FakeTelegramAccount account = new(new FakeFolder("News", chat, chat with { IsPinned = true }));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual(1, result.ReadPage().TotalFound);
        Assert.HasCount(1, ReadQueries(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenFolderHasGroupAndPrivateDialog_ListsThemAsSkipped()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10, new FakeMessage(1, "alpha", MessageDate)),
            new FakeChat(30, new FakeMessage(1, "alpha group", MessageDate)) { Kind = FakeChatKind.BasicGroup },
            new FakeChat(40, new FakeMessage(1, "alpha dialog", MessageDate)) { Kind = FakeChatKind.PrivateDialog });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedSkippedChats = ["InputPeerChat 30", "InputPeerUser 40"];
        SearchPage page = result.ReadPage();
        Assert.AreEqual("alpha", page.Messages.Single().Text);
        CollectionAssert.AreEqual(expectedSkippedChats, page.SkippedChats);
        Assert.IsEmpty(page.Warnings);
        Assert.IsTrue(page.Complete);
        Assert.HasCount(1, ReadQueries(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenChatIsPublicOrPrivate_BuildsLinkToMessage()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeMessage message = new(5, "alpha", MessageDate);
        FakeMessage topicMessage = new(6, "alpha", MessageDate.AddMinutes(-1)) { TopicId = 3 };
        FakeFolder folder = new(
            "News",
            new FakeChat(10, message, topicMessage) { Username = "world_news" },
            new FakeChat(20, message, topicMessage) { Username = null });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedLinks =
        [
            "https://t.me/c/20/5",
            "https://t.me/world_news/5",
            "https://t.me/c/20/3/6",
            "https://t.me/world_news/3/6",
        ];
        CollectionAssert.AreEqual(expectedLinks, result.ReadPage().MessageLinks);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenMessageHasLinks_ReturnsThemOnce()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeMessage message = new(1, "alpha example.com/page", MessageDate)
        {
            UrlInText = "example.com/page",
            TextLinkUrl = "https://example.org/hidden",
            WebPageUrl = "https://example.com/page",
        };
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10, message)));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedLinks = ["https://example.com/page", "https://example.org/hidden"];
        CollectionAssert.AreEqual(expectedLinks, result.ReadPage().Messages.Single().Links);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenMessageHasNoText_ReturnsItOnlyWithWebPage()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeChat chat = new(
            10,
            new FakeMessage(1, null, MessageDate),
            new FakeMessage(2, null, MessageDate) { WebPageUrl = "https://example.com/" });
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPageMessage message = result.ReadPage().Messages.Single();
        Assert.AreEqual("https://t.me/channel10/2", message.Link);
        Assert.AreEqual(string.Empty, message.Text);
        Assert.AreEqual("https://example.com/", message.Links.Single());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenTextLengthIsLimited_CutsTextAtWordOrCharacterBoundary()
    {
        // Arrange
        (string Text, int MaxTextLength, string ExpectedText, bool ExpectedTruncated)[] cases =
        [
            ("alpha beta", 10, "alpha beta", false),
            ("alpha beta", 5, "alpha", true),
            ("alpha beta", 8, "alpha", true),
            ("alphabeta", 5, "alpha", true),
            ("a😀😀", 4, "a😀", true),
        ];
        FakeChat chat = new(
            10,
            new FakeMessage(1, "alpha beta", MessageDate),
            new FakeMessage(2, "alphabeta", MessageDate),
            new FakeMessage(3, "a😀😀", MessageDate));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        List<SearchPageMessage> messages = [];
        foreach ((var text, var maxTextLength, _, _) in cases)
        {
            string[] keywords = [text];
            messages.Add((await server.SearchAsync(new { folder = "News", keywords, from = From, maxTextLength })).ReadPage().Messages.Single());
        }

        CliRunResult run = await server.StopAsync();

        // Assert
        CollectionAssert.AreEqual(
            cases.Select(testCase => (testCase.ExpectedText, testCase.ExpectedTruncated)).ToArray(),
            messages.Select(message => (message.Text, message.TextTruncated)).ToArray());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), [.. cases.Select(_ => ServerLogRecords.SearchSucceeded)]);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorIsPassed_ReturnsNextPagesOfSameSearch()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int messageCount = 5;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, messageCount));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        SearchPage firstPage = (await server.SearchAsync(new { folder = "News", keywords, from = From, pageSize = 2 })).ReadPage();
        SearchPage secondPage = (await server.SearchAsync(new { cursor = firstPage.Page.NextCursor })).ReadPage();
        SearchPage thirdPage = (await server.SearchAsync(new { cursor = secondPage.Page.NextCursor })).ReadPage();
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedLinks = [.. Enumerable.Range(1, messageCount).Reverse().Select(id => $"https://t.me/channel10/{id}")];
        SearchPage[] pages = [firstPage, secondPage, thirdPage];
        CollectionAssert.AreEqual(expectedLinks, pages.SelectMany(page => page.MessageLinks).ToArray());
        Assert.AreEqual(new SearchPagePosition(0, 2, firstPage.Page.NextCursor), firstPage.Page);
        Assert.AreEqual(new SearchPagePosition(2, 2, secondPage.Page.NextCursor), secondPage.Page);
        Assert.AreEqual(new SearchPagePosition(4, 1), thirdPage.Page);
        Assert.IsTrue(pages.All(page => page.TotalFound == messageCount && page.Complete));
        Assert.AreEqual(1, CountTelegramSearches(cli));
        ServerRunAssert.IsCleanWithLog(
            run,
            cli.ReadLog(),
            ServerLogRecords.SearchSucceeded,
            ServerLogRecords.SearchSucceeded,
            ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorIsPassedWithOtherArguments_IgnoresThem()
    {
        // Arrange
        string[] alphaKeywords = ["alpha"];
        string[] betaKeywords = ["beta"];
        FakeChat chat = new(10, new FakeMessage(1, "alpha first", MessageDate), new FakeMessage(2, "alpha second", MessageDate.AddMinutes(1)));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        SearchPage firstPage = (await server.SearchAsync(
            new { folder = "News", keywords = alphaKeywords, from = From, pageSize = 1, maxTextLength = 5 })).ReadPage();
        SearchPage secondPage = (await server.SearchAsync(
            new { cursor = firstPage.Page.NextCursor, folder = "Unknown", keywords = betaKeywords, from = "wrong", pageSize = 500, maxTextLength = 100 })).ReadPage();
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPageMessage message = secondPage.Messages.Single();
        Assert.AreEqual("https://t.me/channel10/1", message.Link);
        Assert.AreEqual("alpha", message.Text);
        Assert.IsTrue(message.TextTruncated);
        Assert.AreEqual(1, CountTelegramSearches(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded, ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenNextPageIsRequested_RepeatsWarningsAndSkippedChats()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10, new FakeMessage(1, "alpha", MessageDate), new FakeMessage(2, "alpha", MessageDate)),
            new FakeChat(20) { SearchFailure = new FakeFailure(400, "CHANNEL_PRIVATE") },
            new FakeChat(30) { Kind = FakeChatKind.BasicGroup });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        SearchPage firstPage = (await server.SearchAsync(new { folder = "News", keywords, from = From, pageSize = 1 })).ReadPage();
        SearchPage secondPage = (await server.SearchAsync(new { cursor = firstPage.Page.NextCursor })).ReadPage();
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.HasCount(1, firstPage.Warnings);
        CollectionAssert.AreEqual(firstPage.Warnings, secondPage.Warnings);
        Assert.AreEqual("InputPeerChat 30", secondPage.SkippedChats.Single());
        Assert.IsFalse(secondPage.Complete);
        ServerRunAssert.IsCleanWithLog(
            run,
            cli.ReadLog(),
            $"[WRN] ChatSearchFailed {firstPage.Warnings.Single()}",
            ServerLogRecords.SearchSucceeded,
            ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSeveralSearchesAreOpen_KeepsTheirPagesSeparate()
    {
        // Arrange
        string[] alphaKeywords = ["alpha"];
        string[] betaKeywords = ["beta"];
        FakeChat chat = new(
            10,
            new FakeMessage(1, "alpha first", MessageDate),
            new FakeMessage(2, "alpha second", MessageDate.AddMinutes(1)),
            new FakeMessage(3, "beta first", MessageDate),
            new FakeMessage(4, "beta second", MessageDate.AddMinutes(1)));
        FakeTelegramAccount account = new(new FakeFolder("News", chat));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult[] firstPages = await Task.WhenAll(
            server.SearchAsync(new { folder = "News", keywords = alphaKeywords, from = From, pageSize = 1 }),
            server.SearchAsync(new { folder = "News", keywords = betaKeywords, from = From, pageSize = 1 }));
        CallToolResult[] secondPages = await Task.WhenAll(firstPages.Select(page => server.SearchAsync(new { cursor = page.ReadPage().Page.NextCursor })));
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedFirstTexts = ["alpha second", "beta second"];
        string[] expectedSecondTexts = ["alpha first", "beta first"];
        CollectionAssert.AreEqual(expectedFirstTexts, firstPages.Select(page => page.ReadPage().Messages.Single().Text).ToArray());
        CollectionAssert.AreEqual(expectedSecondTexts, secondPages.Select(page => page.ReadPage().Messages.Single().Text).ToArray());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), [.. Enumerable.Repeat(ServerLogRecords.SearchSucceeded, 4)]);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorIsUnknown_ReturnsCursorExpired()
    {
        // Arrange
        string[] cursors = ["unknown", "unknown:1", ":1", "unknown:-1", "unknown:one"];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10)));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        List<SearchError> errors = [];
        foreach (var cursor in cursors)
        {
            errors.Add((await server.SearchAsync(new { cursor })).ReadError());
        }

        CliRunResult run = await server.StopAsync();

        // Assert
        foreach (SearchError error in errors)
        {
            Assert.AreEqual("CursorExpired", error.Code);
            Assert.Contains("repeat the search", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        Assert.AreEqual(0, CountTelegramSearches(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), [.. cursors.Select(_ => ServerLogRecords.SearchReturnedError)]);
    }

    [TestMethod]
    [DataRow(null, 20)]
    [DataRow("7", 7)]
    [DataRow("100", 100)]
    [DataRow("101", 20)]
    [DataRow("0", 20)]
    [DataRow("many", 20)]
    public async Task SearchFolderMessagesAsync_WhenPageSizeIsOmitted_UsesConfiguredOrDefaultSize(string? configuredPageSize, int expectedPageSize)
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int messageCount = 110;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, messageCount));
        string[] arguments = configuredPageSize is null ? [] : [$"--Tools:DefaultPageSize={configuredPageSize}"];
        await using McpServerSession server = await cli.StartServerAsync(arguments);

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPage page = result.ReadPage();
        Assert.AreEqual(messageCount, page.TotalFound);
        Assert.AreEqual(expectedPageSize, page.Page.Returned);
        Assert.HasCount(expectedPageSize, page.Messages);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenTelegramReturnsSeveralPages_LoadsAllOfThem()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int messageCount = 250;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, messageCount));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From, pageSize = 100 });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedOffsetIds = ["0", "151", "51"];
        SearchPage page = result.ReadPage();
        Assert.AreEqual(messageCount, page.TotalFound);
        Assert.AreEqual(100, page.Page.Returned);
        Assert.IsTrue(page.Complete);
        CollectionAssert.AreEqual(
            expectedOffsetIds,
            cli.ReadMockCalls()
                .Where(call => call.MethodName == nameof(ITelegramClientWrapper.SearchMessagesAsync))
                .Select(call => call.Arguments[4])
                .ToArray());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    [DataRow("3", 3, true)]
    [DataRow("5", 5, false)]
    [DataRow("0", 5, false)]
    [DataRow("many", 5, false)]
    public async Task SearchFolderMessagesAsync_WhenMatchLimitIsConfigured_KeepsNewestMessages(
        string maxMatches,
        int expectedTotalFound,
        bool expectedTruncated)
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int messageCount = 5;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, messageCount));
        await using McpServerSession server = await cli.StartServerAsync($"--Tools:MaxMatches={maxMatches}");

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPage page = result.ReadPage();
        Assert.AreEqual(expectedTotalFound, page.TotalFound);
        Assert.AreEqual("https://t.me/channel10/5", page.MessageLinks[0]);
        Assert.AreEqual(expectedTruncated, page.Truncated);
        Assert.AreEqual(!expectedTruncated, page.Complete);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenMoreThanThousandMessagesMatch_ReturnsThousandByDefault()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int messageCount = 1001;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, messageCount));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPage page = result.ReadPage();
        Assert.AreEqual(1000, page.TotalFound);
        Assert.IsTrue(page.Truncated);
        Assert.IsFalse(page.Complete);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    [DataRow(null, 8, 2)]
    [DataRow("2", 4, 2)]
    [DataRow("1", 4, 4)]
    public async Task SearchFolderMessagesAsync_WhenSearchesRunAtSameTime_SharesParallelismLimitBetweenThem(
        string? maxParallelSearches,
        int totalChatSearches,
        int expectedSequentialSteps)
    {
        // Arrange
        string[] alphaKeywords = ["alpha"];
        string[] betaKeywords = ["beta"];
        const int searchDuration = 300;
        const int timerInaccuracy = 20;
        FakeChat[] chats = [.. Enumerable.Range(1, totalChatSearches / 2).Select(id => new FakeChat(id))];
        FakeTelegramAccount account = new(new FakeFolder("News", chats)) { SearchDuration = searchDuration };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        string[] arguments = maxParallelSearches is null ? [] : [$"--Telegram:MaxParallelSearches={maxParallelSearches}"];
        await using McpServerSession server = await cli.StartServerAsync(arguments);

        // Act
        var stopwatch = Stopwatch.StartNew();
        CallToolResult[] results = await Task.WhenAll(
            server.SearchAsync(new { folder = "News", keywords = alphaKeywords, from = From }),
            server.SearchAsync(new { folder = "News", keywords = betaKeywords, from = From }));
        stopwatch.Stop();
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.IsTrue(results.All(result => result.ReadPage().Complete));
        Assert.AreEqual(totalChatSearches, CountTelegramSearches(cli));
        Assert.IsGreaterThanOrEqualTo(expectedSequentialSteps * (searchDuration - timerInaccuracy), stopwatch.ElapsedMilliseconds);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded, ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenArgumentsAreInvalid_ReturnsReasonWithoutCallingTelegram()
    {
        // Arrange
        const string invalidFolder = "folder is required when cursor is not set.";
        const string invalidKeywords = "keywords must contain 1 to 10 non-empty words or phrases.";
        const string invalidMatchMode = "matchMode must be \"any\" or \"all\".";
        const string invalidFrom = "from must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.";
        const string invalidTo = "to must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.";
        const string invalidPeriod = "from must not be later than to.";
        const string invalidPageSize = "pageSize must be from 1 to 100.";
        const string invalidMaxTextLength = "maxTextLength must be at least 1.";
        string[] keywords = ["alpha"];
        string[] keywordsWithBlank = ["alpha", " "];
        string?[] keywordsWithNull = ["alpha", null];
        string[] elevenKeywords = [.. Enumerable.Repeat("alpha", 11)];
        (object Arguments, string ExpectedMessage)[] cases =
        [
            (new { }, $"{invalidFolder}; {invalidKeywords}; {invalidFrom}"),
            (new { keywords, from = From }, invalidFolder),
            (new { folder = "  ", keywords, from = From }, invalidFolder),
            (new { folder = "News", from = From }, invalidKeywords),
            (new { folder = "News", keywords = Array.Empty<string>(), from = From }, invalidKeywords),
            (new { folder = "News", keywords = keywordsWithBlank, from = From }, invalidKeywords),
            (new { folder = "News", keywords = keywordsWithNull, from = From }, invalidKeywords),
            (new { folder = "News", keywords = elevenKeywords, from = From }, invalidKeywords),
            (new { folder = "News", keywords, from = From, matchMode = "none" }, invalidMatchMode),
            (new { folder = "News", keywords }, invalidFrom),
            (new { folder = "News", keywords, from = "yesterday" }, invalidFrom),
            (new { folder = "News", keywords, from = "2026-02-30T00:00:00Z" }, invalidFrom),
            (new { folder = "News", keywords, from = From, to = "tomorrow" }, invalidTo),
            (new { folder = "News", keywords, from = From, to = "2025-12-31T23:59:59Z" }, invalidPeriod),
            (new { folder = "News", keywords, from = "2999-01-01T00:00:00Z" }, invalidPeriod),
            (new { folder = "News", keywords, from = From, pageSize = 0 }, invalidPageSize),
            (new { folder = "News", keywords, from = From, pageSize = 101 }, invalidPageSize),
            (new { folder = "News", keywords, from = From, maxTextLength = 0 }, invalidMaxTextLength),
        ];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10)));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        List<SearchError> errors = [];
        foreach ((var arguments, _) in cases)
        {
            errors.Add((await server.SearchAsync(arguments)).ReadError());
        }

        CliRunResult run = await server.StopAsync();

        // Assert
        CollectionAssert.AreEqual(cases.Select(testCase => new SearchError("InvalidArguments", testCase.ExpectedMessage)).ToArray(), errors);
        Assert.IsFalse(cli.ReadMockCalls().Any(call => call.MethodName != nameof(ITelegramClientWrapper.Dispose)));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), [.. cases.Select(_ => ServerLogRecords.SearchReturnedError)]);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenFolderDoesNotExist_ReturnsAvailableFolders()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(new FakeFolder("Work"), new FakeFolder("Новости"));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchError expectedError = new("FolderNotFound", "FolderNotFound: folder was not found. Available folders: Work, Новости");
        Assert.AreEqual(expectedError, result.ReadError());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenAccountHasNoFolders_ReturnsFolderNotFound()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new();
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchError expectedError = new("FolderNotFound", "FolderNotFound: folder was not found. Available folders: none");
        Assert.AreEqual(expectedError, result.ReadError());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSessionFileDoesNotExist_ReturnsNotAuthorizedWithoutConnecting()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new() { SettingsError = TelegramSettingsError.SessionNotFound };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        AssertNotAuthorized(result);
        Assert.IsFalse(HasCall(cli, nameof(ITelegramClientWrapper.ConnectAsync)));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSessionFileIsInUse_ReturnsSessionUnavailableAndLogsReason()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new() { IsSessionFileInUse = true };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchError expectedError = new(
            "SessionUnavailable",
            "SessionUnavailable: the Telegram session file cannot be opened, most likely because another process uses it. Stop other TelegramMcp processes and repeat the search.");
        Assert.AreEqual(expectedError, result.ReadError());
        Assert.IsFalse(HasCall(cli, nameof(ITelegramClientWrapper.ConnectAsync)));
        IReadOnlyList<string> log = cli.ReadLog();
        ServerRunAssert.IsCleanWithLog(
            run,
            log,
            "[WRN] SessionFileUnavailable The Telegram session file cannot be opened, most likely because another process uses it.",
            ServerLogRecords.SearchReturnedError);
        Assert.Contains(line => line.EndsWith("The file is being used by another process.", StringComparison.Ordinal), log);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSessionHasNoUser_ReturnsNotAuthorizedWithoutConnecting()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new() { IsAuthorized = false };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        AssertNotAuthorized(result);
        Assert.IsFalse(HasCall(cli, nameof(ITelegramClientWrapper.ConnectAsync)));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSessionIsRevokedBeforeConnection_ReturnsNotAuthorized()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new() { ConnectFailure = new FakeFailure(401, "AUTH_KEY_UNREGISTERED") };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        AssertNotAuthorized(result);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSessionIsRevokedDuringSearch_ReturnsNotAuthorized()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10, new FakeMessage(1, "alpha", MessageDate)),
            new FakeChat(20) { SearchFailure = new FakeFailure(401, "SESSION_REVOKED") });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        AssertNotAuthorized(result);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenTelegramSettingsAreInvalid_ReturnsTheirDescription()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const string description = "Telegram:ApiHash is not valid.";
        FakeTelegramAccount account = new() { SettingsError = TelegramSettingsError.InvalidConfiguration, SettingsErrorDescription = description };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual(new SearchError("TelegramError", $"TelegramError: {description}"), result.ReadError());
        Assert.IsFalse(HasCall(cli, nameof(ITelegramClientWrapper.ConnectAsync)));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    [DataRow(500, "INTERNAL", "INTERNAL")]
    [DataRow(420, "FLOOD_WAIT_X", "flood wait")]
    public async Task SearchFolderMessagesAsync_WhenTelegramRejectsFolderRequest_ReturnsTelegramErrorAndLogsReason(
        int rpcCode,
        string rpcMessage,
        string expectedReason)
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(new FakeFolder("News")) { GetFoldersFailure = new FakeFailure(rpcCode, rpcMessage) };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual(new SearchError("TelegramError", "TelegramError: Telegram or network request failed."), result.ReadError());
        ServerRunAssert.IsCleanWithLog(
            run,
            cli.ReadLog(),
            $"[WRN] TelegramSearchFailed Telegram search failed ({expectedReason}).",
            ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenNetworkFailsOnConnection_HidesDetailsFromClient()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const string failureMessage = "Unable to connect to 192.0.2.1:443";
        FakeTelegramAccount account = new(new FakeFolder("News")) { ConnectFailure = new FakeFailure(null, failureMessage) };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual(new SearchError("TelegramError", "TelegramError: Telegram or network request failed."), result.ReadError());
        Assert.DoesNotContain(failureMessage, run.StandardOutput);
        ServerRunAssert.IsCleanWithLog(
            run,
            cli.ReadLog(),
            "[WRN] TelegramSearchFailed Telegram search failed (IOException).",
            ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenEveryChatFails_ReturnsTelegramError()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new("News", new FakeChat(10) { SearchFailure = new FakeFailure(null, "Connection is lost") });
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual(new SearchError("TelegramError", "TelegramError: Telegram or network request failed."), result.ReadError());
        ServerRunAssert.IsCleanWithLog(
            run,
            cli.ReadLog(),
            "[WRN] ChatSearchFailed Chat InputPeerChannel 10 skipped: Telegram search failed (IOException).",
            ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenChatFailsOnFirstKeyword_DoesNotSearchOtherKeywordsInIt()
    {
        // Arrange
        string[] keywords = ["alpha", "beta"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10) { SearchFailure = new FakeFailure(420, "FLOOD_WAIT_X") },
            new FakeChat(20, new FakeMessage(1, "beta", MessageDate)));
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPage page = result.ReadPage();
        Assert.AreEqual(1, page.TotalFound);
        Assert.AreEqual("Chat InputPeerChannel 10 skipped: Telegram search failed (flood wait).", page.Warnings.Single());
        Assert.AreEqual(3, CountTelegramSearches(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), $"[WRN] ChatSearchFailed {page.Warnings.Single()}", ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    [DataRow(420, "FLOOD_WAIT_X", "flood wait")]
    [DataRow(400, "CHANNEL_PRIVATE", "CHANNEL_PRIVATE")]
    [DataRow(null, "Connection to 192.0.2.1 is lost", "IOException")]
    public async Task SearchFolderMessagesAsync_WhenOneChatFails_ReturnsOtherResultsWithWarning(int? rpcCode, string failureMessage, string expectedReason)
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeFolder folder = new(
            "News",
            new FakeChat(10) { SearchFailure = new FakeFailure(rpcCode, failureMessage) },
            new FakeChat(20, new FakeMessage(1, "alpha", MessageDate)));
        FakeTelegramAccount account = new(folder);
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchPage page = result.ReadPage();
        Assert.AreEqual("https://t.me/channel20/1", page.MessageLinks.Single());
        Assert.AreEqual($"Chat InputPeerChannel 10 skipped: Telegram search failed ({expectedReason}).", page.Warnings.Single());
        Assert.IsFalse(page.Complete);
        Assert.IsFalse(page.Truncated);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), $"[WRN] ChatSearchFailed {page.Warnings.Single()}", ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenPreviousCallFailed_KeepsServerWorking()
    {
        // Arrange
        string[] keywords = ["alpha"];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10, new FakeMessage(1, "alpha", MessageDate))));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CallToolResult failedResult = await server.SearchAsync(new { folder = "Unknown", keywords, from = From });
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual("FolderNotFound", failedResult.ReadError().Code);
        Assert.AreEqual(1, result.ReadPage().TotalFound);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchReturnedError, ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCredentialsAreConfigured_KeepsThemOutOfLogAndOutput()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const string apiId = "918273645";
        const string apiHash = "0123456789abcdef0123456789abcdef";
        const string phoneNumber = "+19998887766";
        FakeTelegramAccount account = new(new FakeFolder("News")) { ConnectFailure = new FakeFailure(null, "Connection failed") };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        cli.SetEnvironmentVariable("Telegram__ApiId", apiId);
        cli.SetEnvironmentVariable("Telegram__ApiHash", apiHash);
        cli.SetEnvironmentVariable("Telegram__Phone", phoneNumber);
        await using McpServerSession server = await cli.StartServerAsync("--Logging:File:Level=Verbose");

        // Act
        await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        ServerRunAssert.IsClean(run);
        var log = string.Join(Environment.NewLine, cli.ReadLog());
        StringAssert.Contains(log, "[VRB]");
        foreach (var secret in new[] { apiId, apiHash, phoneNumber })
        {
            Assert.DoesNotContain(secret, log);
            Assert.DoesNotContain(secret, run.StandardOutput);
        }
    }

    [TestMethod]
    [DataRow(null, 31)]
    [DataRow("3", 3)]
    [DataRow("0", 31)]
    [DataRow("many", 31)]
    public async Task SearchFolderMessagesAsync_WhenOldLogFilesExist_KeepsConfiguredOrDefaultNumberOfNewest(
        string? retainedFiles,
        int expectedFileCount)
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int oldFileCount = 35;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, 1));
        string[] oldFilesFromNewest =
        [
            .. Enumerable.Range(1, oldFileCount)
                .Select(daysAgo => DateTime.Now.AddDays(-daysAgo).ToString("'server-'yyyyMMdd'.log'", CultureInfo.InvariantCulture)),
        ];
        Directory.CreateDirectory(cli.LogDirectory);
        foreach (var fileName in oldFilesFromNewest)
        {
            await File.WriteAllTextAsync(Path.Combine(cli.LogDirectory, fileName), string.Empty);
        }

        string[] arguments = retainedFiles is null ? [] : [$"--Logging:File:RetainedFiles={retainedFiles}"];
        await using McpServerSession server = await cli.StartServerAsync(arguments);

        // Act
        await server.SearchAsync(new { folder = "News", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] remainingFiles = [.. Directory.EnumerateFiles(cli.LogDirectory).Select(path => Path.GetFileName(path))];
        Assert.HasCount(expectedFileCount, remainingFiles);
        CollectionAssert.AreEquivalent(
            oldFilesFromNewest.Take(expectedFileCount - 1).ToArray(),
            remainingFiles.Intersect(oldFilesFromNewest).ToArray());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenArgumentTypesAreWrong_ReturnsNamesOfWrongArguments()
    {
        // Arrange
        string[] keywords = ["alpha"];
        (object Arguments, string ExpectedMessage)[] cases =
        [
            (new { folder = "News", keywords = "alpha", from = From }, "keywords must be an array of strings."),
            (new { folder = "News", keywords = new object[] { "alpha", 5 }, from = From }, "keywords must be an array of strings."),
            (new { folder = "News", keywords, from = From, pageSize = "abc" }, "pageSize must be an integer."),
            (new { folder = "News", keywords, from = From, maxTextLength = 1.5 }, "maxTextLength must be an integer."),
            (new { folder = 5, keywords, from = true }, "folder must be a string.; from must be a string."),
        ];
        FakeTelegramAccount account = new(new FakeFolder("News", new FakeChat(10)));
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        List<SearchError> errors = [];
        foreach ((var arguments, _) in cases)
        {
            errors.Add((await server.SearchAsync(arguments)).ReadError());
        }

        CliRunResult run = await server.StopAsync();

        // Assert
        CollectionAssert.AreEqual(cases.Select(testCase => new SearchError("InvalidArguments", testCase.ExpectedMessage)).ToArray(), errors);
        Assert.AreEqual(0, CountTelegramSearches(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), [.. cases.Select(_ => ServerLogRecords.SearchReturnedError)]);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorPointsPastLastMessage_ReturnsCursorExpired()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int messageCount = 2;
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => SetUpChat(telegramClient, messageCount));
        await using McpServerSession server = await cli.StartServerAsync();
        SearchPage firstPage = (await server.SearchAsync(new { folder = "News", keywords, from = From, pageSize = 1 })).ReadPage();
        var searchId = firstPage.Page.NextCursor!.Split(':')[0];

        // Act
        CallToolResult result = await server.SearchAsync(new { cursor = $"{searchId}:{messageCount}" });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchError expectedError = new(
            "CursorExpired",
            "CursorExpired: the cursor points past the end of the search results. Use nextCursor of the previous response or repeat the search.");
        Assert.AreEqual(expectedError, result.ReadError());
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded, ServerLogRecords.SearchReturnedError);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenClientCancelsSearch_LogsCancellationAndServesNextSearch()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int chatCount = 8;
        FakeChat[] chats = [.. Enumerable.Range(1, chatCount).Select(id => new FakeChat(id))];
        FakeChat nextSearchChat = new(100, new FakeMessage(1, "alpha", MessageDate));
        FakeTelegramAccount account = new(new FakeFolder("News", chats), new FakeFolder("Work", nextSearchChat)) { SearchDuration = 1000 };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();
        using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(500));

        // Act
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => server.SearchAsync(new { folder = "News", keywords, from = From }, cancellation.Token));
        CallToolResult nextResult = await server.SearchAsync(new { folder = "Work", keywords, from = From });
        CliRunResult run = await server.StopAsync();

        // Assert
        Assert.AreEqual(1, nextResult.ReadPage().TotalFound);
        Assert.IsLessThan(chatCount, CountTelegramSearches(cli));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchCanceled, ServerLogRecords.SearchSucceeded);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenClientDisconnectsDuringSearch_StopsSearchAndReleasesTelegramClient()
    {
        // Arrange
        string[] keywords = ["alpha"];
        const int chatCount = 12;
        FakeChat[] chats = [.. Enumerable.Range(1, chatCount).Select(id => new FakeChat(id))];
        FakeTelegramAccount account = new(new FakeFolder("News", chats), new FakeFolder("Empty")) { SearchDuration = 1000 };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();
        await server.SearchAsync(new { folder = "Empty", keywords, from = From });

        // Act
        Task<CallToolResult> search = server.SearchAsync(new { folder = "News", keywords, from = From });
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        CliRunResult run = await server.StopAsync();

        // Assert
        await Assert.ThrowsAsync<Exception>(() => search);
        Assert.IsLessThan(chatCount, CountTelegramSearches(cli));
        Assert.AreEqual(nameof(ITelegramClientWrapper.Dispose), cli.ReadMockCalls()[^1].MethodName);
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog(), ServerLogRecords.SearchSucceeded, ServerLogRecords.SearchCanceled);
    }

    private static string?[] ReadQueries(TelegramMcpCli cli) =>
    [
        .. cli.ReadMockCalls()
            .Where(call => call.MethodName == nameof(ITelegramClientWrapper.SearchMessagesAsync))
            .Select(call => call.Arguments[1]),
    ];

    /// <summary>
    /// Sets up the folder "News" with one chat. The messages are created in the CLI process,
    /// because a large account does not fit into the environment variable that passes it there.
    /// </summary>
    private static void SetUpChat(ITelegramClientWrapper telegramClient, int messageCount)
    {
        FakeMessage[] messages = [.. Enumerable.Range(1, messageCount).Select(id => new FakeMessage(id, "alpha", MessageDate.AddMinutes(id)))];
        FakeTelegramAccount.SetUp(telegramClient, new FakeTelegramAccount(new FakeFolder("News", new FakeChat(10, messages))));
    }

    private static int CountTelegramSearches(TelegramMcpCli cli) =>
        cli.ReadMockCalls().Count(call => call.MethodName == nameof(ITelegramClientWrapper.SearchMessagesAsync));

    private static void AssertNotAuthorized(CallToolResult result)
    {
        SearchError error = result.ReadError();
        Assert.AreEqual("NotAuthorized", error.Code);
        StringAssert.Contains(error.Message, "TelegramMcp --auth");
    }

    private static bool HasCall(TelegramMcpCli cli, string methodName)
    {
        IReadOnlyList<MockCall> calls = cli.ReadMockCalls();
        return calls.Any(call => call.MethodName == methodName);
    }
}
