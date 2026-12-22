namespace Sulimov.TelegramMcp.Tools.Tests;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using NSubstitute;
using Sulimov.TelegramMcp.TelegramClient;

[TestClass]
[DoNotParallelize]
public sealed class TelegramToolsTests
{
    private static readonly IMessageSearchService SearchServiceMock = Substitute.For<IMessageSearchService>();
    private static readonly ILogger<TelegramTools> LoggerMock = Substitute.For<ILogger<TelegramTools>>();

    private static IEnumerable<object?[]> InvalidKeywords =>
    [
        [null],
        [new string?[] { "word", " " }],
        [new string?[] { "word", string.Empty }],
        [new string?[] { "word", null }],
        [Enumerable.Range(1, 11).Select(index => $"word{index}").ToArray()],
    ];

    [TestInitialize]
    public void ClearMockCalls()
    {
        SearchServiceMock.ClearReceivedCalls();
        LoggerMock.ClearReceivedCalls();
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSearchReturnsNotAuthorized_ReturnsNotAuthorizedError()
    {
        // Arrange
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateNotAuthorized());
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder",
            keywords: ["word"],
            from: "2020-01-01T00:00:00Z");
        var text = ((TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(FolderSearchStatus.NotAuthorized.ToString(), document.RootElement.GetProperty("code").GetString());
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenConfigurationIsInvalid_ReturnsTelegramErrorWithDetails()
    {
        // Arrange
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateInvalidConfiguration("Telegram ApiHash must contain exactly 32 hexadecimal characters."));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder",
            keywords: ["word"],
            from: "2020-01-01T00:00:00Z");
        var text = ((TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(FolderSearchStatus.TelegramError.ToString(), document.RootElement.GetProperty("code").GetString());
        StringAssert.Contains(document.RootElement.GetProperty("message").GetString()!, "32 hexadecimal characters");
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenFolderIsNotFound_ReturnsAvailableFolders()
    {
        // Arrange
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateFolderNotFound(["Work", "News"]));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult response = await tools.SearchFolderMessagesAsync(
            folder: "missing", keywords: ["word"], from: "2020-01-01T00:00:00Z");
        var text = ((TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsTrue(response.IsError);
        Assert.AreEqual(FolderSearchStatus.FolderNotFound.ToString(), document.RootElement.GetProperty("code").GetString());
        StringAssert.Contains(document.RootElement.GetProperty("message").GetString()!, "Work, News");
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSearchThrows_LogsTelegramSearchFailedWarning()
    {
        // Arrange
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<FolderSearchResult>(new IOException("Search failed.")));
        LoggerMock.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), LoggerMock);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(LogLevel.Warning, GetLogArguments(LoggerMock, "TelegramSearchFailed")[0]);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task SearchFolderMessagesAsync_WhenServiceThrowsUnexpectedException_ReturnsTelegramErrorAndLogsIt(bool continuation, bool cancellation)
    {
        // Arrange
        Exception exception = cancellation
            ? new OperationCanceledException()
            : new InvalidOperationException("Unexpected failure.");
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<FolderSearchResult>(exception));
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<FolderSearchResult>(exception));
        LoggerMock.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), LoggerMock);

        // Act
        CallToolResult result = continuation
            ? await tools.SearchFolderMessagesAsync(cursor: "id:1")
            : await tools.SearchFolderMessagesAsync(folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);
        var logArguments = GetLogArguments(LoggerMock, "TelegramSearchFailed");

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(FolderSearchStatus.TelegramError.ToString(), document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("TelegramError: search failed.", document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual(LogLevel.Warning, logArguments[0]);
        Assert.AreSame(exception, logArguments[3]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SearchFolderMessagesAsync_WhenSuccessResultHasNoPage_ReturnsInternalErrorAndLogsIt(bool continuation)
    {
        // Arrange
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateSuccess(null!));
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateSuccess(null!));
        LoggerMock.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), LoggerMock);

        // Act
        CallToolResult result = continuation
            ? await tools.SearchFolderMessagesAsync(cursor: "id:1")
            : await tools.SearchFolderMessagesAsync(folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);
        var logArguments = GetLogArguments(LoggerMock, "InvalidFolderSearchResult");

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InternalError", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("InternalError: unable to process the search result.", document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual(LogLevel.Error, logArguments[0]);
        StringAssert.Contains(logArguments[2]!.ToString()!, FolderSearchStatus.Success.ToString());
        StringAssert.Contains(logArguments[2]!.ToString()!, "False");
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSearchSucceeds_ReturnsPageAndNextCursor()
    {
        // Arrange
        FolderSearchPage page = new(
            "id",
            2,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "text data", [])],
            [],
            [],
            false,
            true,
            6);
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateSuccess(page));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult response = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z", maxTextLength: 6);
        var text = ((TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsFalse(response.IsError);
        Assert.AreEqual(2, document.RootElement.GetProperty("totalFound").GetInt32());
        Assert.AreEqual("text", document.RootElement.GetProperty("messages")[0].GetProperty("text").GetString());
        Assert.IsTrue(document.RootElement.GetProperty("messages")[0].GetProperty("textTruncated").GetBoolean());
        Assert.AreEqual("id:1", document.RootElement.GetProperty("page").GetProperty("nextCursor").GetString());
    }

    [TestMethod]
    [DataRow("one two three", 9, "one two", true)]
    [DataRow("one two", 3, "one", true)]
    [DataRow("one\ntwo", 5, "one", true)]
    [DataRow("one\ttwo", 5, "one", true)]
    [DataRow("one\r\ntwo", 5, "one", true)]
    [DataRow("one  two", 5, "one", true)]
    [DataRow("one\u00a0two", 5, "one", true)]
    [DataRow("longword", 4, "long", true)]
    [DataRow("a😀b", 2, "a", true)]
    [DataRow(" longword", 5, "longw", true)]
    [DataRow("\n\nlongword", 1, "l", true)]
    [DataRow(" one two", 5, "one", true)]
    [DataRow(" word", 4, "word", true)]
    [DataRow("short text", 10, "short text", false)]
    public async Task SearchFolderMessagesAsync_WhenTextExceedsMaxTextLength_TruncatesAtWhitespaceOrSafeLimit(string text, int length, string expected, bool truncated)
    {
        // Arrange
        FolderSearchPage page = new(
            "id",
            1,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, text, [])],
            [],
            [],
            false,
            true,
            length);
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateSuccess(page));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z", maxTextLength: length);

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);
        JsonElement message = document.RootElement.GetProperty("messages")[0];

        // Assert
        Assert.IsFalse(result.IsError);
        Assert.AreEqual(expected, message.GetProperty("text").GetString());
        Assert.AreEqual(truncated, message.GetProperty("textTruncated").GetBoolean());
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenRequestIsCanceled_LogsCancellationAndRethrows()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromCanceled<FolderSearchResult>(cancellation.Token));
        LoggerMock.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), LoggerMock);

        // Act
        await Assert.ThrowsAsync<OperationCanceledException>(() => tools.SearchFolderMessagesAsync(
            folder: "folder",
            keywords: ["word"],
            from: "2020-01-01T00:00:00Z",
            cancellationToken: cancellation.Token));

        // Assert
        Assert.AreEqual(LogLevel.Information, GetLogArguments(LoggerMock, "TelegramSearchCanceled")[0]);
        Assert.AreEqual(1, LoggerMock.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ILogger.Log)));
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorIsOutOfRange_ReturnsCursorExpiredWithReason()
    {
        // Arrange
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateCursorOutOfRange());
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult response = await tools.SearchFolderMessagesAsync(cursor: "id:999");
        using var document = JsonDocument.Parse(((TextContentBlock)response.Content.Single()).Text);

        // Assert
        Assert.IsTrue(response.IsError);
        Assert.AreEqual(FolderSearchStatus.CursorExpired.ToString(), document.RootElement.GetProperty("code").GetString());
        StringAssert.Contains(document.RootElement.GetProperty("message").GetString(), "past the end of the search results");
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorSearchIsExpired_ReturnsCursorExpired()
    {
        // Arrange
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateCursorExpired());
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult response = await tools.SearchFolderMessagesAsync(cursor: "missing:0");
        var text = ((TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsTrue(response.IsError);
        Assert.AreEqual(FolderSearchStatus.CursorExpired.ToString(), document.RootElement.GetProperty("code").GetString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("id")]
    [DataRow(":1")]
    [DataRow("id:")]
    [DataRow("id:-1")]
    [DataRow("id:abc")]
    [DataRow("id:2147483648")]
    [DataRow("aWQ6LTE")]
    public async Task SearchFolderMessagesAsync_WhenCursorIsInvalid_DoesNotCallSearchService(string cursor)
    {
        // Arrange
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(cursor: cursor);

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(
            cursor.Length == 0 ? "InvalidArguments" : FolderSearchStatus.CursorExpired.ToString(),
            document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual(0, GetServiceCallArguments(nameof(IMessageSearchService.SearchInFolderAsync)).Length);
        Assert.AreEqual(0, GetServiceCallArguments(nameof(IMessageSearchService.GetPageAsync)).Length);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenReturnedCursorIsPassed_RequestsNextPage()
    {
        // Arrange
        FolderSearchPage page = new(
            "id",
            2,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "text", [])],
            [],
            [],
            false,
            true);
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateSuccess(page));
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateCursorExpired());
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult first = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");
        using var document = JsonDocument.Parse(((TextContentBlock)first.Content.Single()).Text);
        var cursor = document.RootElement.GetProperty("page").GetProperty("nextCursor").GetString();

        await tools.SearchFolderMessagesAsync(cursor: cursor);

        // Assert
        var pageCalls = GetServiceCallArguments(nameof(IMessageSearchService.GetPageAsync));
        Assert.AreEqual("id:1", cursor);
        Assert.AreEqual(1, pageCalls.Length);
        Assert.AreEqual("id", pageCalls[0][0]);
        Assert.AreEqual(1, pageCalls[0][1]);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenCursorIsSet_IgnoresOtherArguments()
    {
        // Arrange
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateCursorExpired());
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);
        const string cursor = "id:3";

        // Act
        CallToolResult page = await tools.SearchFolderMessagesAsync(
            cursor: cursor, folder: string.Empty, keywords: [], matchMode: "invalid", from: "invalid", pageSize: 0, maxTextLength: 0);
        using var pageJson = JsonDocument.Parse(((TextContentBlock)page.Content.Single()).Text);

        // Assert
        var pageCalls = GetServiceCallArguments(nameof(IMessageSearchService.GetPageAsync));
        Assert.AreEqual(FolderSearchStatus.CursorExpired.ToString(), pageJson.RootElement.GetProperty("code").GetString());
        Assert.AreEqual(1, pageCalls.Length);
        Assert.AreEqual("id", pageCalls[0][0]);
        Assert.AreEqual(3, pageCalls[0][1]);
    }

    [TestMethod]
    [DataRow(3, 100, 100, true)]
    [DataRow(2, null, null, false)]
    public async Task SearchFolderMessagesAsync_WhenCursorIsSet_UsesOriginalTextLimit(int total, int? pageSize, int? maxTextLength, bool hasNextPage)
    {
        // Arrange
        FolderSearchPage page = new(
            "id",
            total,
            1,
            [new FoundMessage("https://t.me/channel/2", "channel", DateTimeOffset.UnixEpoch, "abcdef", [])],
            [],
            [],
            false,
            true,
            3);
        SearchServiceMock.GetPageAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateSuccess(page));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            cursor: "id:1", pageSize: pageSize, maxTextLength: maxTextLength);

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);
        JsonElement message = document.RootElement.GetProperty("messages")[0];

        // Assert
        var pageCalls = GetServiceCallArguments(nameof(IMessageSearchService.GetPageAsync));
        JsonElement pageJson = document.RootElement.GetProperty("page");
        if (hasNextPage)
        {
            Assert.AreEqual("id:2", pageJson.GetProperty("nextCursor").GetString());
        }
        else
        {
            Assert.IsFalse(pageJson.TryGetProperty("nextCursor", out _));
        }

        Assert.AreEqual("abc", message.GetProperty("text").GetString());
        Assert.IsTrue(message.GetProperty("textTruncated").GetBoolean());
        Assert.AreEqual(1, pageCalls.Length);
        Assert.AreEqual("id", pageCalls[0][0]);
        Assert.AreEqual(1, pageCalls[0][1]);
    }

    [TestMethod]
    [DataRow("2020-01-01", "2020-01-02T00:00:00Z", "from")]
    [DataRow("2020-01-01T00:00:00Z", "2020-01-02", "to")]
    public async Task SearchFolderMessagesAsync_WhenDateHasInvalidFormat_ReturnsInvalidArgumentsWithRequiredFormat(string from, string to, string parameter)
    {
        // Arrange
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: from, to: to);

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual($"{parameter} must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.", document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual(0, GetServiceCallArguments(nameof(IMessageSearchService.SearchInFolderAsync)).Length);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenAllArgumentsAreInvalid_ReportsEveryError()
    {
        // Arrange
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: string.Empty, keywords: [], matchMode: "invalid", from: "invalid", to: "invalid", pageSize: 0, maxTextLength: 0);

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual(
            "pageSize must be from 1 to 100.; maxTextLength must be at least 1.; folder is required when cursor is not set.; " +
            "keywords must contain 1 to 10 non-empty words or phrases.; matchMode must be \"any\" or \"all\".; " +
            "from must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.; to must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.",
            document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual(0, GetServiceCallArguments(nameof(IMessageSearchService.SearchInFolderAsync)).Length);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenFromIsLaterThanTo_ReportsItAlongsideOtherErrors()
    {
        // Arrange
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: string.Empty, keywords: ["word"], from: "2020-01-02T00:00:00Z", to: "2020-01-01T00:00:00Z");

        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);

        // Assert
        Assert.AreEqual("folder is required when cursor is not set.; from must not be later than to.", document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual(0, GetServiceCallArguments(nameof(IMessageSearchService.SearchInFolderAsync)).Length);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenArgumentsAreValid_PassesNormalizedRequest()
    {
        // Arrange
        FolderSearchRequest? request = null;
        SearchServiceMock.SearchInFolderAsync(Arg.Do<FolderSearchRequest>(value => request = value), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateFolderNotFound([]));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        await tools.SearchFolderMessagesAsync(
            folder: " Work ", keywords: [" word "], matchMode: " ALL ", from: "2020-01-01T00:00:00Z", to: "2020-01-02T00:00:00Z", pageSize: 5, maxTextLength: 3);

        // Assert
        var searchCalls = GetServiceCallArguments(nameof(IMessageSearchService.SearchInFolderAsync));
        Assert.AreEqual(1, searchCalls.Length);
        Assert.IsNotNull(request);
        Assert.AreEqual("Work", request.FolderTitle);
        Assert.AreEqual("word", request.Keywords.Single());
        Assert.AreEqual(MatchMode.All, request.MatchMode);
        Assert.AreEqual(5, request.PageSize);
        Assert.AreEqual(3, request.MaxTextLength);
        Assert.AreEqual(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), request.From);
        Assert.AreEqual(new DateTimeOffset(2020, 1, 2, 0, 0, 0, TimeSpan.Zero), request.To);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenSearchReturnsTelegramError_ReturnsTelegramError()
    {
        // Arrange
        SearchServiceMock.SearchInFolderAsync(Arg.Any<FolderSearchRequest>(), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateTelegramError());
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");
        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(FolderSearchStatus.TelegramError.ToString(), document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("TelegramError: Telegram or network request failed.", document.RootElement.GetProperty("message").GetString());
    }

    [TestMethod]
    [DynamicData(nameof(InvalidKeywords))]
    public async Task SearchFolderMessagesAsync_WhenKeywordsAreInvalid_ReturnsInvalidArguments(string?[]? keywords)
    {
        // Arrange
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: keywords!, from: "2020-01-01T00:00:00Z");
        using var document = JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("keywords must contain 1 to 10 non-empty words or phrases.", document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual(0, GetServiceCallArguments(nameof(IMessageSearchService.SearchInFolderAsync)).Length);
    }

    [TestMethod]
    public async Task SearchFolderMessagesAsync_WhenTenKeywordsAreGiven_PassesAllOfThem()
    {
        // Arrange
        string[] keywords = [.. Enumerable.Range(1, 10).Select(index => $"word{index}")];
        FolderSearchRequest? request = null;
        SearchServiceMock.SearchInFolderAsync(Arg.Do<FolderSearchRequest>(value => request = value), Arg.Any<CancellationToken>())
            .Returns(FolderSearchResult.CreateFolderNotFound([]));
        TelegramTools tools = new(SearchServiceMock, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        // Act
        await tools.SearchFolderMessagesAsync(folder: "folder", keywords: keywords, from: "2020-01-01T00:00:00Z");

        // Assert
        Assert.IsNotNull(request);
        CollectionAssert.AreEqual(keywords, request.Keywords.ToArray());
    }

    private static object?[][] GetServiceCallArguments(string methodName) =>
    [
        .. SearchServiceMock.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == methodName)
            .Select(call => call.GetArguments()),
    ];

    private static object?[] GetLogArguments(ILogger<TelegramTools> logger, string eventName) =>
        logger.ReceivedCalls()
            .Select(call => call.GetArguments())
            .Single(arguments => arguments.Length > 1 && arguments[1] is EventId eventId && eventId.Name == eventName);
}
