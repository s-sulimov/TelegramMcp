namespace Sulimov.TelegramMcp.Tools.Tests;

using System.Text.Json;
using ModelContextProtocol.Protocol;
using Sulimov.TelegramMcp.TelegramClient;

[TestClass]
public sealed class CallToolResultExtensionsTests
{
    [TestMethod]
    public void WithError_WhenCalled_SerializesErrorAsJsonText()
    {
        // Arrange
        CallToolResult result = new CallToolResult().WithError("InvalidArguments", "Invalid input.");

        // Act
        var text = ((TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("InvalidArguments", document.RootElement.GetProperty("code").GetString());
        Assert.AreEqual("Invalid input.", document.RootElement.GetProperty("message").GetString());
    }

    [TestMethod]
    public void WithSearchPage_WhenMoreMessagesRemain_SerializesMessagesAndNextCursor()
    {
        // Arrange
        FolderSearchPage page = new(
            "search-id",
            2,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "message text", [])],
            [],
            [],
            false,
            true);

        // Act
        CallToolResult result = new CallToolResult().WithSearchPage(page);
        var text = ((TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsFalse(result.IsError);
        Assert.AreEqual(2, document.RootElement.GetProperty("totalFound").GetInt32());
        Assert.AreEqual("search-id:1", document.RootElement.GetProperty("page").GetProperty("nextCursor").GetString());
        Assert.AreEqual("message text", document.RootElement.GetProperty("messages")[0].GetProperty("text").GetString());
    }

    [TestMethod]
    public void WithSearchPage_WhenPageIsLast_OmitsNextCursor()
    {
        // Arrange
        FolderSearchPage page = new(
            "search-id",
            1,
            0,
            [new FoundMessage("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "message text", [])],
            [],
            [],
            false,
            true);

        // Act
        CallToolResult result = new CallToolResult().WithSearchPage(page);
        var text = ((TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        Assert.IsFalse(document.RootElement.GetProperty("page").TryGetProperty("nextCursor", out _));
    }

    [TestMethod]
    public void WithSearchPage_WhenWarningsAndSkippedChatsExist_SerializesThemSeparately()
    {
        // Arrange
        FolderSearchPage page = new(
            "search-id",
            0,
            0,
            [],
            ["Chat InputPeerChannel 456 skipped: Telegram search failed (flood wait)."],
            ["InputPeerChat 123"],
            false,
            false);

        // Act
        CallToolResult result = new CallToolResult().WithSearchPage(page);
        var text = ((TextContentBlock)result.Content.Single()).Text;
        using var document = JsonDocument.Parse(text);

        // Assert
        JsonElement warnings = document.RootElement.GetProperty("warnings");
        JsonElement skippedChats = document.RootElement.GetProperty("skippedChats");
        Assert.AreEqual(1, warnings.GetArrayLength());
        StringAssert.Contains(warnings[0].GetString()!, "Telegram search failed");
        Assert.AreEqual(1, skippedChats.GetArrayLength());
        Assert.AreEqual("InputPeerChat 123", skippedChats[0].GetString());
    }
}
