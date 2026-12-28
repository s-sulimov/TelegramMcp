namespace Sulimov.TelegramMcp.Tools.Tests;

using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using NSubstitute;

[TestClass]
public sealed class ToolArgumentTypeFilterTests
{
    [TestMethod]
    [DataRow("folder", "5", "folder must be a string.")]
    [DataRow("matchMode", "true", "matchMode must be a string.")]
    [DataRow("from", "{}", "from must be a string.")]
    [DataRow("to", "[]", "to must be a string.")]
    [DataRow("cursor", "1", "cursor must be a string.")]
    [DataRow("keywords", "\"alpha\"", "keywords must be an array of strings.")]
    [DataRow("keywords", "[\"alpha\", 5]", "keywords must be an array of strings.")]
    [DataRow("pageSize", "\"abc\"", "pageSize must be an integer.")]
    [DataRow("pageSize", "1.5", "pageSize must be an integer.")]
    [DataRow("maxTextLength", "3000000000", "maxTextLength must be an integer.")]
    public async Task Apply_WhenArgumentTypeIsWrong_ReturnsErrorWithArgumentNameWithoutCallingTool(string name, string json, string expectedError)
    {
        // Arrange
        CallToolRequestParams call = CreateCall(TelegramTools.SearchToolName, name, json);

        // Act
        (CallToolResult result, var toolCalled) = await CallThroughFilterAsync(call);

        // Assert
        Assert.IsFalse(toolCalled);
        AssertInvalidArguments(expectedError, result);
    }

    [TestMethod]
    public async Task Apply_WhenSeveralArgumentTypesAreWrong_ReturnsAllErrors()
    {
        // Arrange
        CallToolRequestParams call = CreateCall(TelegramTools.SearchToolName, "folder", "5");
        call.Arguments!["pageSize"] = JsonElement.Parse("true");

        // Act
        (CallToolResult result, var toolCalled) = await CallThroughFilterAsync(call);

        // Assert
        Assert.IsFalse(toolCalled);
        AssertInvalidArguments("folder must be a string.; pageSize must be an integer.", result);
    }

    [TestMethod]
    [DataRow("folder", "\"News\"")]
    [DataRow("folder", "null")]
    [DataRow("keywords", "[\"alpha\", null]")]
    [DataRow("pageSize", "20")]
    [DataRow("pageSize", "\"20\"")]
    [DataRow("pageSize", "null")]
    [DataRow("unknown", "{}")]
    public async Task Apply_WhenArgumentCanBeConverted_CallsTool(string name, string json)
    {
        // Arrange
        CallToolRequestParams call = CreateCall(TelegramTools.SearchToolName, name, json);

        // Act
        (_, var toolCalled) = await CallThroughFilterAsync(call);

        // Assert
        Assert.IsTrue(toolCalled);
    }

    [TestMethod]
    public async Task Apply_WhenAnotherToolIsCalled_CallsIt()
    {
        // Arrange
        CallToolRequestParams call = CreateCall("another_tool", "folder", "5");

        // Act
        (_, var toolCalled) = await CallThroughFilterAsync(call);

        // Assert
        Assert.IsTrue(toolCalled);
    }

    [TestMethod]
    public async Task Apply_WhenCallHasNoArguments_CallsTool()
    {
        // Arrange
        CallToolRequestParams call = new() { Name = TelegramTools.SearchToolName };

        // Act
        (_, var toolCalled) = await CallThroughFilterAsync(call);

        // Assert
        Assert.IsTrue(toolCalled);
    }

    private static async Task<(CallToolResult Result, bool ToolCalled)> CallThroughFilterAsync(CallToolRequestParams call)
    {
        var toolCalled = false;
        McpRequestHandler<CallToolRequestParams, CallToolResult> handler = ToolArgumentTypeFilter.Apply((_, _) =>
        {
            toolCalled = true;
            return ValueTask.FromResult(new CallToolResult());
        });
        RequestContext<CallToolRequestParams> request = new(
            Substitute.For<McpServer>(),
            new JsonRpcRequest { Method = RequestMethods.ToolsCall },
            call);

        CallToolResult result = await handler(request, CancellationToken.None);
        return (result, toolCalled);
    }

    private static void AssertInvalidArguments(string expectedMessage, CallToolResult result)
    {
        Assert.IsTrue(result.IsError);
        JsonElement error = result.StructuredContent!.Value;
        Assert.AreEqual("InvalidArguments", error.GetProperty("code").GetString());
        Assert.AreEqual(expectedMessage, error.GetProperty("message").GetString());
    }

    private static CallToolRequestParams CreateCall(string toolName, string argumentName, string argumentJson) => new()
    {
        Name = toolName,
        Arguments = new Dictionary<string, JsonElement> { [argumentName] = JsonElement.Parse(argumentJson) },
    };
}
