namespace Sulimov.TelegramMcp.Tools.Tests;

using System.Text.Json;
using ModelContextProtocol.Protocol;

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
    public void FindErrors_WhenArgumentTypeIsWrong_ReturnsArgumentName(string name, string json, string expectedError)
    {
        // Arrange
        CallToolRequestParams call = CreateCall(TelegramTools.SearchToolName, name, json);

        // Act
        List<string> errors = ToolArgumentTypeFilter.FindErrors(call);

        // Assert
        Assert.AreEqual(expectedError, errors.Single());
    }

    [TestMethod]
    [DataRow("folder", "\"News\"")]
    [DataRow("folder", "null")]
    [DataRow("keywords", "[\"alpha\", null]")]
    [DataRow("pageSize", "20")]
    [DataRow("pageSize", "\"20\"")]
    [DataRow("pageSize", "null")]
    [DataRow("unknown", "{}")]
    public void FindErrors_WhenArgumentCanBeConverted_ReturnsNoErrors(string name, string json)
    {
        // Arrange
        CallToolRequestParams call = CreateCall(TelegramTools.SearchToolName, name, json);

        // Act
        List<string> errors = ToolArgumentTypeFilter.FindErrors(call);

        // Assert
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void FindErrors_WhenAnotherToolIsCalled_ReturnsNoErrors()
    {
        // Arrange
        CallToolRequestParams call = CreateCall("another_tool", "folder", "5");

        // Act
        List<string> errors = ToolArgumentTypeFilter.FindErrors(call);

        // Assert
        Assert.IsEmpty(errors);
    }

    private static CallToolRequestParams CreateCall(string toolName, string argumentName, string argumentJson) => new()
    {
        Name = toolName,
        Arguments = new Dictionary<string, JsonElement> { [argumentName] = JsonElement.Parse(argumentJson) },
    };
}
