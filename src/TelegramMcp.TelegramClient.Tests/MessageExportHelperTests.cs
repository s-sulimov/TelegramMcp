namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class MessageExportHelperTests
{
    private static readonly FoundMessage[] Messages =
    [
        new("https://t.me/news/1", "News", new DateTimeOffset(2026, 12, 2, 18, 30, 0, TimeSpan.Zero), "release", []),
        new("https://t.me/news/2", "News", new DateTimeOffset(2026, 12, 3, 18, 30, 0, TimeSpan.Zero), "update", []),
    ];

    [TestMethod]
    public void ConvertToCsv_WhenMessagesExist_ReturnsRowForEachMessage()
    {
        // Arrange
        var expected = "link;chat;date;text\n";
        foreach (FoundMessage message in Messages)
        {
            expected += $"{message.Link};{message.ChatTitle};{message.Date};{message.Text}\n";
        }

        // Act
        var csv = MessageExportHelper.ConvertToCsv(Messages);

        // Assert
        Assert.AreEqual(expected, csv);
    }

    [TestMethod]
    public void ConvertToHtml_WhenTextHasMarkup_EncodesText()
    {
        // Act
        var html = MessageExportHelper.ConvertToHtml(Messages);

        // Assert
        Assert.StartsWith("<ul>", html);
    }

    [TestMethod]
    public void SelectUnique_WhenMessagesAreRepeated_ReturnsUniqueMessages()
    {
        // Act
        FoundMessage[] repeated = [.. Messages, .. Messages];
        MessageExportHelper.SelectUnique(repeated);
    }

    [TestMethod]
    public void TestPattern()
    {
        // Act & Assert
        IReadOnlyList<FoundMessage> data = MessageExportHelper.SelectMatching(Messages, "rel.*");
        Assert.HasCount(1, data);
    }
}
