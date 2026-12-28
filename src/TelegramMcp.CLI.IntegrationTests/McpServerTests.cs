namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>The CLI in the MCP server mode without searches: the tool description, the log settings and the server lifetime.</summary>
[TestClass]
public sealed class McpServerTests
{
    [TestMethod]
    public async Task ListToolsAsync_WhenServerIsStarted_DescribesOnlySearchTool()
    {
        // Arrange
        FakeTelegramAccount account = new();
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        IList<McpClientTool> tools = await server.Client.ListToolsAsync();
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedParameters = ["folder", "keywords", "matchMode", "from", "to", "pageSize", "maxTextLength", "cursor"];
        Tool tool = tools.Single().ProtocolTool;
        Assert.AreEqual("search_folder_messages", tool.Name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(tool.Description));
        Assert.IsTrue(tool.Annotations?.ReadOnlyHint);
        JsonProperty[] parameters = [.. tool.InputSchema.GetProperty("properties").EnumerateObject()];
        CollectionAssert.AreEqual(expectedParameters, parameters.Select(parameter => parameter.Name).ToArray());
        Assert.IsTrue(parameters.All(parameter => !string.IsNullOrWhiteSpace(parameter.Value.GetProperty("description").GetString())));
        ServerRunAssert.IsCleanWithLog(run, cli.ReadLog());
    }

    [TestMethod]
    public async Task RunServer_WhenClientDisconnects_Exits()
    {
        // Arrange
        FakeTelegramAccount account = new();
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CliRunResult run = await server.StopAsync();

        // Assert
        IReadOnlyList<string> log = cli.ReadLog();
        ServerRunAssert.IsCleanWithLog(run, log);
        Assert.Contains(line => line.EndsWith("Application is shutting down...", StringComparison.Ordinal), log);
    }

    [TestMethod]
    public async Task RunServer_WhenLogPathIsNotConfigured_WritesLogNextToExecutable()
    {
        // Arrange
        FakeTelegramAccount account = new();
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        cli.UseDefaultLogPath();
        await using McpServerSession server = await cli.StartServerAsync();

        // Act
        CliRunResult run = await server.StopAsync();

        // Assert
        ServerRunAssert.IsClean(run);
        Assert.Contains(line => line.Contains("Application started.", StringComparison.Ordinal), cli.ReadLog());
    }

    [TestMethod]
    [DataRow(null, true, false)]
    [DataRow("unknown", true, false)]
    [DataRow("42", true, false)]
    [DataRow("Debug", true, true)]
    [DataRow("Warning", false, false)]
    public async Task RunServer_WhenLogLevelIsConfigured_WritesOnlyAllowedRecords(
        string? logLevel,
        bool expectedInformationRecords,
        bool expectedDebugRecords)
    {
        // Arrange
        FakeTelegramAccount account = new();
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        string[] arguments = logLevel is null ? [] : [$"--Logging:File:Level={logLevel}"];
        await using McpServerSession server = await cli.StartServerAsync(arguments);

        // Act
        await Assert.ThrowsAsync<McpException>(async () => await server.Client.CallToolAsync("unknown_tool"));
        CliRunResult run = await server.StopAsync();

        // Assert
        IReadOnlyList<string> log = cli.ReadLog();
        ServerRunAssert.IsClean(run);
        Assert.Contains(line => line.Contains(" [ERR] ", StringComparison.Ordinal), log);
        Assert.AreEqual(expectedInformationRecords, log.Any(line => line.Contains(" [INF] ", StringComparison.Ordinal)));
        Assert.AreEqual(expectedDebugRecords, log.Any(line => line.Contains(" [DBG] ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task RunServer_WhenTelegramLibraryLogs_WritesItsRecordsOnlyToFile()
    {
        // Arrange
        Dictionary<int, string> libraryLog = new()
        {
            [0] = "library trace",
            [1] = "library debug",
            [2] = "library information",
            [3] = "library warning",
            [4] = "library error",
            [5] = "library failure",
        };
        FakeTelegramAccount account = new(new FakeFolder("News")) { LibraryLog = libraryLog };
        using var cli = TelegramMcpCli.Create<ITelegramClientWrapper>(telegramClient => FakeTelegramAccount.SetUp(telegramClient, account));
        await using McpServerSession server = await cli.StartServerAsync("--Logging:File:Level=Verbose");
        string[] keywords = ["alpha"];

        // Act
        await server.SearchAsync(new { folder = "News", keywords, from = "2026-01-01T00:00:00Z" });
        CliRunResult run = await server.StopAsync();

        // Assert
        string[] expectedRecords =
        [
            "[VRB] WTelegramTrace library trace",
            "[DBG] WTelegramDebug library debug",
            "[INF] WTelegramInformation library information",
            "[WRN] WTelegramWarning library warning",
            "[ERR] WTelegramError library error",
            "[FTL] WTelegramCritical library failure",
        ];
        ServerRunAssert.IsClean(run);
        CollectionAssert.AreEqual(
            expectedRecords,
            cli.ReadLog().Where(line => line.Contains(" WTelegram", StringComparison.Ordinal)).Select(line => line[line.IndexOf('[', StringComparison.Ordinal)..]).ToArray());
    }

    [TestMethod]
    [DataRow("12345", "0123456789abcdef0123456789abcdef", "NotAuthorized", null)]
    [DataRow("12345", "fedcba9876543210fedcba9876543210", "TelegramError", null)]
    [DataRow("12345", "wrong", "TelegramError", "ApiHash")]
    [DataRow("wrong", "0123456789abcdef0123456789abcdef", "TelegramError", "ApiId")]
    public async Task RunServer_WhenCredentialsAreConfigured_PassesThemToTelegramClient(
        string apiId,
        string apiHash,
        string expectedCode,
        string? expectedSettingInMessage)
    {
        // Arrange
        // The real Telegram client stays in place: only the authorization service, which the server does not use, is replaced.
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(telegramClient => LeaveMockUnconfigured(telegramClient));
        cli.CreateUnauthorizedSession("0123456789abcdef0123456789abcdef");
        cli.SetEnvironmentVariable("Telegram__ApiId", apiId);
        cli.SetEnvironmentVariable("Telegram__ApiHash", apiHash);
        await using McpServerSession server = await cli.StartServerAsync();
        string[] keywords = ["alpha"];

        // Act
        CallToolResult result = await server.SearchAsync(new { folder = "News", keywords, from = "2026-01-01T00:00:00Z" });
        CliRunResult run = await server.StopAsync();

        // Assert
        SearchError error = result.ReadError();
        Assert.AreEqual(expectedCode, error.Code);
        StringAssert.Contains(error.Message, expectedSettingInMessage ?? string.Empty);
        ServerRunAssert.IsClean(run);
    }

    private static void LeaveMockUnconfigured(ITelegramAuthorizationClientWrapper telegramClient) =>
        ArgumentNullException.ThrowIfNull(telegramClient);
}
