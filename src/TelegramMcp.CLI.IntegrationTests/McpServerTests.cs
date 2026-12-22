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
        Tool tool = tools.First(item => item.Name == "search_folder_messages").ProtocolTool;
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
}
