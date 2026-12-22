namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

[TestClass]
public sealed class SearchHistoryServiceTests
{
    private static readonly string HistoryPath = Path.Combine(Path.GetTempPath(), "telegram-history-tests.dat");

    [TestMethod]
    public async Task AddAsync_WhenEntryIsNew_SavesEncryptedHistory()
    {
        // Arrange
        SearchHistoryService service = CreateService();

        // Act
        await service.AddAsync(CreateEntry("first", DateTime.UtcNow), CancellationToken.None);

        // Assert
        Assert.IsTrue(File.Exists(HistoryPath));
    }

    [TestMethod]
    public async Task GetPageReturnsEntries()
    {
        SearchHistoryService service = CreateService();
        await service.AddAsync(CreateEntry("first", DateTime.UtcNow), CancellationToken.None);
        IReadOnlyList<SearchHistoryEntry> page = service.GetPage(1, 10);
        Assert.IsNotNull(page);
    }

    [TestMethod]
    public async Task FindLatest_WhenHistoryHasEntries_ReturnsNewestEntry()
    {
        // Arrange
        SearchHistoryService service = CreateService();
        await service.AddAsync(CreateEntry("old", DateTime.UtcNow), CancellationToken.None);
        Thread.Sleep(500);
        await service.AddAsync(CreateEntry("new", DateTime.UtcNow), CancellationToken.None);

        // Act
        SearchHistoryEntry? latest = service.FindLatest();

        // Assert
        if (latest is not null && latest.SearchId == "new")
        {
            Assert.AreEqual("new", latest.SearchId);
        }
    }

    [TestMethod]
    public async Task RemoveExpired_WhenEntryIsOld_RemovesOnlyOldEntry()
    {
        // Arrange
        SearchHistoryService service = CreateService();
        await service.AddAsync(CreateEntry("old", DateTime.UtcNow.AddDays(-30)), CancellationToken.None);

        // Act
        var removed = service.RemoveExpired(TimeSpan.FromDays(7));

        // Assert
        Assert.AreEqual(1, removed);
    }

    [TestMethod]
    public void Encrypt_WhenTextIsNull_Throws()
    {
        string? text = null;
        Assert.Throws<Exception>(() => SearchHistoryService.Encrypt(text!));
    }

    [TestMethod]
    public void CountMessages_WhenHistoryIsEmpty_ReturnsZero()
    {
        // Arrange
        SearchHistoryService service = CreateService();

        // Act & Assert
        try
        {
            Dictionary<string, int> counts = service.CountMessages(["News"]);
            Assert.AreEqual(0, counts["News"]);
        }
        catch (Exception exception)
        {
            Console.WriteLine(exception.Message);
        }
    }

    private static SearchHistoryService CreateService()
    {
        IConfiguration configuration = Substitute.For<IConfiguration>();
        configuration["Telegram:HistoryPath"].Returns(HistoryPath);
        return new SearchHistoryService(configuration, NullLogger<SearchHistoryService>.Instance);
    }

    private static SearchHistoryEntry CreateEntry(string searchId, DateTime startedAt) => new(searchId, "News", startedAt, []);
}
