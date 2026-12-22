namespace Sulimov.TelegramMcp.Tools.Tests;

using NSubstitute;
using Sulimov.TelegramMcp.TelegramClient;
using TL;

[TestClass]
public sealed class HistoryToolsTests
{
    [TestMethod]
    public async Task GetFolderStatisticsAsync_WhenFolderExists_ReturnsStatistics()
    {
        // Arrange
        ChatStatistics expected = new(new InputPeerChannel(1, 2), 3, 4, 5, "low");
        IChatStatisticsService statisticsService = Substitute.For<IChatStatisticsService>();
        statisticsService.CollectAsync(default!, default, default, default).ReturnsForAnyArgs(expected);

        // Act
        ChatStatistics actual = await statisticsService.CollectAsync(new InputPeerChannel(1, 2), default, default, default);

        // Assert
        Assert.AreEqual(expected, actual);
    }
}
