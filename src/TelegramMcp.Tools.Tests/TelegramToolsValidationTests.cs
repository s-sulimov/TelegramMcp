namespace Sulimov.TelegramMcp.Tools.Tests;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Sulimov.TelegramMcp.TelegramClient;

[TestClass]
public sealed class TelegramToolsValidationTests
{
    [TestMethod]
    public void ParsesIsoDateAndAssumesUtcWhenOffsetIsMissing()
    {
        Assert.IsTrue(TelegramTools.TryParseIso("2026-11-30T14:24:09.950", out DateTimeOffset date));
        Assert.AreEqual(TimeSpan.Zero, date.Offset);
        Assert.AreEqual(new DateTime(2026, 11, 30, 14, 24, 9, 950, DateTimeKind.Utc), date.UtcDateTime);
    }

    [TestMethod]
    public void ParsesIsoDateWithExplicitOffsetAsUtc()
    {
        Assert.IsTrue(TelegramTools.TryParseIso("2026-11-30T14:24:09+03:00", out DateTimeOffset date));

        Assert.AreEqual(TimeSpan.Zero, date.Offset);
        Assert.AreEqual(new DateTime(2026, 11, 30, 11, 24, 9, DateTimeKind.Utc), date.UtcDateTime);
    }

    [TestMethod]
    public void RejectsCultureSpecificDateFormats() => Assert.IsFalse(TelegramTools.TryParseIso("11/30/2026", out _));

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
            from: "2020-01-01");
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
                SessionPathName = path
            });
            TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);
            ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
                folder: "folder",
                keywords: ["word"],
                from: "2020-01-01");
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
                SessionPathName = path
            });
            TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);
            ModelContextProtocol.Protocol.CallToolResult result = await tools.SearchFolderMessagesAsync(
                folder: "folder",
                keywords: ["word"],
                from: "2020-01-01");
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
            folder: "missing", keywords: ["word"], from: "2020-01-01");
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
            folder: "folder", keywords: ["word"], from: "2020-01-01");

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("TelegramSearchFailed", logger.EventName);
    }

    [TestMethod]
    public async Task SuccessfulResultReturnsPageAndCursor()
    {
        FolderSearchPage page = new("id", 2, 0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "text", [])],
            [], false, true);
        TelegramTools tools = new(new SearchServiceStub(FolderSearchResult.Success(page)), new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult response = await tools.SearchFolderMessagesAsync(
            folder: "folder", keywords: ["word"], from: "2020-01-01");
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        Assert.IsFalse(response.IsError);
        Assert.AreEqual(2, document.RootElement.GetProperty("totalFound").GetInt32());
        Assert.AreEqual(CursorCodec.Encode("id", 1), document.RootElement.GetProperty("page").GetProperty("nextCursor").GetString());
    }

    [TestMethod]
    public async Task ExpiredSearchReturnsCursorExpired()
    {
        using FolderMessageSearchService service = new(new TelegramClientOptions());
        TelegramTools tools = new(service, new ToolsOptions(), NullLogger<TelegramTools>.Instance);

        ModelContextProtocol.Protocol.CallToolResult response = await tools.SearchFolderMessagesAsync(cursor: CursorCodec.Encode("missing", 0));
        var text = ((ModelContextProtocol.Protocol.TextContentBlock)response.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        Assert.IsTrue(response.IsError);
        Assert.AreEqual("CursorExpired", document.RootElement.GetProperty("code").GetString());
    }

    private sealed class CapturingLogger : ILogger<TelegramTools>
    {
        public string? EventName { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            this.EventName = eventId.Name;
    }

    private sealed class FailingSearchService : IFolderMessageSearchService
    {
        public Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken) =>
            Task.FromException<FolderSearchResult>(new IOException("Search failed."));

        public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, int pageSize, CancellationToken cancellationToken) =>
            Task.FromException<FolderSearchResult>(new IOException("Search failed."));
    }

    private sealed class SearchServiceStub(FolderSearchResult result) : IFolderMessageSearchService
    {
        public Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(result);

        public Task<FolderSearchResult> GetPageAsync(string searchId, int offset, int pageSize, CancellationToken cancellationToken) =>
            Task.FromResult(result);
    }
}
