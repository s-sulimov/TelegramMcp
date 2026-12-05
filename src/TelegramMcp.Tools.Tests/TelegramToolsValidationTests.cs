namespace Sulimov.TelegramMcp.Tools.Tests;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Sulimov.TelegramMcp.TelegramClient;

[TestClass]
public sealed class TelegramToolsValidationTests
{
    [TestMethod]
    public void ParsesExactUtcDate()
    {
        Assert.IsTrue(TelegramTools.TryParseIso("2026-11-30T14:24:09Z", out DateTimeOffset date));
        Assert.AreEqual(TimeSpan.Zero, date.Offset);
        Assert.AreEqual(new DateTime(2026, 11, 30, 14, 24, 9, DateTimeKind.Utc), date.UtcDateTime);
    }

    [TestMethod]
    [DataRow("2026-11-30")]
    [DataRow("2026-11-30T14:24:09")]
    [DataRow("2026-11-30T14:24:09+00:00")]
    [DataRow("2026-11-30T14:24:09.950Z")]
    [DataRow("2026-11-30t14:24:09Z")]
    [DataRow("2026-11-30T14:24:09z")]
    [DataRow("2026-02-30T14:24:09Z")]
    [DataRow(" 2026-11-30T14:24:09Z")]
    [DataRow("11/30/2026")]
    public void RejectsDatesOutsideExactUtcFormat(string value) =>
        Assert.IsFalse(TelegramTools.TryParseIso(value, out _));

    [TestMethod]
    public void ErrorResponseIncludesJsonInTextContent()
    {
        ModelContextProtocol.Protocol.CallToolResult result = TelegramTools.Error("InvalidArguments", "Invalid input.");
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("Invalid input.", document.RootElement.GetProperty("message").GetString());
    }

    [TestMethod]
    public async Task MissingTelegramSessionReturnsNotAuthorized()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        using FolderMessageSearchService service = new(new TelegramClientOptions { SessionPathName = path });
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder",
            keywords: ["word"],
            from: "2020-01-01T00:00:00Z");
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("NotAuthorized", document.RootElement.GetProperty("code").GetString());
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public async Task InvalidApiHashReturnsActionableErrorWithoutLeakingValue()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using (File.Create(path))
            {
            }

            using FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = 123,
                ApiHash = "invalid",
                SessionPathName = path,
            });
            TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);
            ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
                folder: "folder",
                keywords: ["word"],
                from: "2020-01-01T00:00:00Z");
            var text = ((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text;
            using var document = JsonDocument.Parse(text);

            Assert.IsTrue(result.IsError);
            Assert.AreEqual("TelegramError", document.RootElement.GetProperty("code").GetString());
            StringAssert.Contains(document.RootElement.GetProperty("message").GetString()!, "32 hexadecimal characters");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task LockedSessionReturnsActionableError()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows sharing violations are required for this test.");
        }

        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using FileStream session = new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = 123,
                ApiHash = "00000000000000000000000000000000",
                SessionPathName = path,
            });
            TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);
            ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
                folder: "folder",
                keywords: ["word"],
                from: "2020-01-01T00:00:00Z");
            var text = ((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text;
            using var document = JsonDocument.Parse(text);

            Assert.IsTrue(result.IsError);
            Assert.AreEqual("TelegramError", document.RootElement.GetProperty("code").GetString());
            StringAssert.Contains(document.RootElement.GetProperty("message").GetString()!, "session file is in use");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task FolderNotFoundResultReturnsAvailableFolders()
    {
        var result = FolderSearchResult.FolderNotFound(["Work", "News"]);
        TelegramTools tools = new(new SearchServiceStub(result), new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult response = await tools.SearchFolderMessagesAsync(
            folder: "missing", keywords: ["word"], from: "2020-01-01T00:00:00Z");
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual("FolderNotFound", document.RootElement.GetProperty("code").GetString());
        StringAssert.Contains(document.RootElement.GetProperty("message").GetString()!, "Work, News");
    }

    [TestMethod]
    public async Task SearchFailureLogsEventName()
    {
        CapturingLogger logger = new();
        TelegramTools tools = new(new FailingSearchService(), new ToolsOptions(), logger);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("TelegramSearchFailed", logger.EventName);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task InvalidSearchResultReturnsErrorAndLogs(bool continuation)
    {
        CapturingLogger logger = new();
        TelegramTools tools = new(new SearchServiceStub(FolderSearchResult.Success(null!)), new ToolsOptions(), logger);

        ModelContextProtocol.Protocol.CallToolResult result = continuation
            ? await tools.SearchFolderMessagesAsync(cursor: "id:1")
            : await tools.SearchFolderMessagesAsync(folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InternalError", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("InternalError: unable to process the search result.", document.RootElement.GetProperty("message").GetString());
        Assert.AreEqual("InvalidFolderSearchResult", logger.EventName);
        Assert.AreEqual(LogLevel.Error, logger.Level);
        StringAssert.Contains(logger.Message!, "Success");
        StringAssert.Contains(logger.Message!, "False");
    }

    [TestMethod]
    public async Task SuccessfulResultReturnsPageAndCursor()
    {
        FolderSearchPage page = new(
            "id",
            2,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "text data", [])],
            [],
            false,
            true,
            6);
        TelegramTools tools = new(new SearchServiceStub(FolderSearchResult.Success(page)), new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult response = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z", maxTextLength: 6);
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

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
    [DataRow("short text", 10, "short text", false)]
    public async Task SearchTruncatesTextAtWhitespaceOrSafeLimit(string text, int length, string expected, bool truncated)
    {
        FolderSearchPage page = new(
            "id",
            1,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, text, [])],
            [],
            false,
            true,
            length);
        TelegramTools tools = new(new SearchServiceStub(FolderSearchResult.Success(page)), new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z", maxTextLength: length);

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        Assert.IsFalse(result.IsError);
        JsonElement message = document.RootElement.GetProperty("messages")[0];
        Assert.AreEqual(expected, message.GetProperty("text").GetString());
        Assert.AreEqual(truncated, message.GetProperty("textTruncated").GetBoolean());
    }

    [TestMethod]
    public async Task ExpiredSearchReturnsCursorExpired()
    {
        using FolderMessageSearchService service = new(new TelegramClientOptions());
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult response = await tools.SearchFolderMessagesAsync(cursor: "missing:0");
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual("CursorExpired", document.RootElement.GetProperty("code").GetString());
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
    public async Task InvalidCursorDoesNotReachSearchService(string cursor)
    {
        SearchServiceStub service = new(FolderSearchResult.NotAuthorized());
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(cursor: cursor);

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(cursor.Length == 0 ? "InvalidArguments" : "CursorExpired", document.RootElement.GetProperty("code").GetString());
        Assert.IsNull(service.Request);
        Assert.IsNull(service.PageSearchId);
    }

    [TestMethod]
    public async Task ReturnedCursorCanBeUsedToRequestNextPage()
    {
        FolderSearchPage page = new(
            "id",
            2,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "text", [])],
            [],
            false,
            true);
        SearchServiceStub service = new(FolderSearchResult.Success(page));
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult first = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01T00:00:00Z");
        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)first.Content.Single()).Text);
        var cursor = document.RootElement.GetProperty("page").GetProperty("nextCursor").GetString();

        await tools.SearchFolderMessagesAsync(cursor: cursor);

        Assert.AreEqual("id:1", cursor);
        Assert.AreEqual("id", service.PageSearchId);
        Assert.AreEqual(1, service.PageOffset);
    }

    [TestMethod]
    public async Task CursorIgnoresAllOtherArguments()
    {
        SearchServiceStub service = new(FolderSearchResult.CursorExpired());
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);
        const string cursor = "id:3";

        ModelContextProtocol.Protocol.CallToolResult page = await tools.SearchFolderMessagesAsync(
            cursor: cursor, folder: string.Empty, keywords: [], matchMode: "invalid", from: "invalid", pageSize: 0, maxTextLength: 0);
        using var pageJson = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)page.Content.Single()).Text);
        Assert.AreEqual("CursorExpired", pageJson.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("id", service.PageSearchId);
        Assert.AreEqual(3, service.PageOffset);
    }

    [TestMethod]
    [DataRow(3, 100, 100, true)]
    [DataRow(2, null, null, false)]
    public async Task ContinuationUsesOriginalTextLimit(int total, int? pageSize, int? maxTextLength, bool hasNextPage)
    {
        FolderSearchPage page = new(
            "id",
            total,
            1,
            [new FoundMessage("https://t.me/channel/2", "channel", DateTimeOffset.UnixEpoch, "abcdef", [])],
            [],
            false,
            true,
            3);
        SearchServiceStub service = new(FolderSearchResult.Success(page));
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            cursor: "id:1", pageSize: pageSize, maxTextLength: maxTextLength);

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        JsonElement message = document.RootElement.GetProperty("messages")[0];
        Assert.AreEqual("abc", message.GetProperty("text").GetString());
        Assert.IsTrue(message.GetProperty("textTruncated").GetBoolean());
        JsonElement pageJson = document.RootElement.GetProperty("page");
        if (hasNextPage)
        {
            Assert.AreEqual("id:2", pageJson.GetProperty("nextCursor").GetString());
        }
        else
        {
            Assert.IsFalse(pageJson.TryGetProperty("nextCursor", out _));
        }

        Assert.AreEqual(1, service.PageOffset);
    }

    [TestMethod]
    [DataRow("2020-01-01", "2020-01-02T00:00:00Z", "from")]
    [DataRow("2020-01-01T00:00:00Z", "2020-01-02", "to")]
    public async Task RejectsInvalidDateWithRequiredFormat(string from, string to, string parameter)
    {
        SearchServiceStub service = new(FolderSearchResult.FolderNotFound([]));
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: from, to: to);

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual($"{parameter} must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.", document.RootElement.GetProperty("message").GetString());
        Assert.IsNull(service.Request);
    }

    [TestMethod]
    public async Task ReportsAllInvalidSearchArguments()
    {
        SearchServiceStub service = new(FolderSearchResult.FolderNotFound([]));
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: string.Empty, keywords: [], matchMode: "invalid", from: "invalid", to: "invalid", pageSize: 0, maxTextLength: 0);

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual(
            "pageSize must be from 1 to 100.; maxTextLength must be at least 1.; folder is required when cursor is not set.; " +
            "keywords must contain 1 to 10 non-empty words or phrases.; matchMode must be \"any\" or \"all\".; " +
            "from must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.; to must be a valid UTC date in yyyy-MM-ddTHH:mm:ssZ format.",
            document.RootElement.GetProperty("message").GetString());
        Assert.IsNull(service.Request);
    }

    [TestMethod]
    public async Task ReportsDateOrderingAlongsideOtherErrors()
    {
        SearchServiceStub service = new(FolderSearchResult.FolderNotFound([]));
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
            folder: string.Empty, keywords: ["word"], from: "2020-01-02T00:00:00Z", to: "2020-01-01T00:00:00Z");

        using var document = JsonDocument.Parse(((ModelContextProtocol.Protocol.TextContentBlock)result.Content.Single()).Text);
        Assert.AreEqual("folder is required when cursor is not set.; from must not be later than to.", document.RootElement.GetProperty("message").GetString());
        Assert.IsNull(service.Request);
    }

    [TestMethod]
    public async Task NewSearchPassesNormalizedArgumentsToService()
    {
        SearchServiceStub service = new(FolderSearchResult.FolderNotFound([]));
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        await tools.SearchFolderMessagesAsync(
            folder: " Work ", keywords: [" word "], matchMode: " ALL ", from: "2020-01-01T00:00:00Z", to: "2020-01-02T00:00:00Z", pageSize: 5, maxTextLength: 3);

        Assert.IsNotNull(service.Request);
        Assert.AreEqual("Work", service.Request.FolderTitle);
        Assert.AreEqual("word", service.Request.Keywords.Single());
        Assert.AreEqual(MatchMode.All, service.Request.MatchMode);
        Assert.AreEqual(5, service.Request.PageSize);
        Assert.AreEqual(3, service.Request.MaxTextLength);
        Assert.AreEqual(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), service.Request.From);
        Assert.AreEqual(new DateTimeOffset(2020, 1, 2, 0, 0, 0, TimeSpan.Zero), service.Request.To);
    }

    private sealed class CapturingLogger : ILogger<TelegramTools>
    {
        public string? EventName { get; private set; }
        public LogLevel Level { get; private set; }
        public string? Message { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            this.EventName = eventId.Name;
            this.Level = logLevel;
            this.Message = formatter(state, exception);
        }
    }

    private sealed class FailingSearchService : IFolderMessageSearchService
    {
        public Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken) =>
            Task.FromException<FolderSearchResult>(new IOException("Search failed."));

        public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, CancellationToken cancellationToken) =>
            Task.FromException<FolderSearchResult>(new IOException("Search failed."));
    }

    private sealed class SearchServiceStub(FolderSearchResult result) : IFolderMessageSearchService
    {
        public FolderSearchRequest? Request { get; private set; }
        public string? PageSearchId { get; private set; }
        public int PageOffset { get; private set; }

        public Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken)
        {
            this.Request = request;
            return Task.FromResult(result);
        }

        public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, CancellationToken cancellationToken)
        {
            this.PageSearchId = searchId;
            this.PageOffset = offset;
            return Task.FromResult(result);
        }
    }
}
