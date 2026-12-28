namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class FolderSearchCacheTests
{
    private const int Capacity = 20;

    [TestMethod]
    public void Get_WhenSearchIsStored_ReturnsStoredSnapshot()
    {
        // Arrange
        using FolderSearchCache cache = new();
        SearchResultSnapshot snapshot = CreateSnapshot("search-1");

        // Act
        cache.Store(snapshot);

        // Assert
        Assert.AreSame(snapshot, cache.Get("search-1"));
    }

    [TestMethod]
    public void Get_WhenSearchIsUnknown_ReturnsNull()
    {
        // Arrange
        using FolderSearchCache cache = new();
        cache.Store(CreateSnapshot("search-1"));

        // Act
        SearchResultSnapshot? snapshot = cache.Get("search-2");

        // Assert
        Assert.IsNull(snapshot);
    }

    [TestMethod]
    public void Store_WhenSearchIdIsAlreadyStored_ReplacesSnapshot()
    {
        // Arrange
        using FolderSearchCache cache = new();
        SearchResultSnapshot replacement = CreateSnapshot("search-1", pageSize: 50);
        cache.Store(CreateSnapshot("search-1", pageSize: 10));

        // Act
        cache.Store(replacement);

        // Assert
        Assert.AreSame(replacement, cache.Get("search-1"));
    }

    [TestMethod]
    public void Store_WhenCapacityIsNotReached_KeepsAllSnapshots()
    {
        // Arrange
        using FolderSearchCache cache = new();
        var searchIds = CreateSearchIds(Capacity);

        // Act
        foreach (var searchId in searchIds)
        {
            cache.Store(CreateSnapshot(searchId));
        }

        // Assert
        Assert.AreEqual(Capacity, CountStoredSnapshots(cache, searchIds));
    }

    [TestMethod]
    public void Store_WhenCapacityIsReached_EvictsOlderSnapshotsAndKeepsNewOne()
    {
        // Arrange
        using FolderSearchCache cache = new();
        var searchIds = CreateSearchIds(Capacity);
        foreach (var searchId in searchIds)
        {
            cache.Store(CreateSnapshot(searchId));
        }

        SearchResultSnapshot newSnapshot = CreateSnapshot("search-new");

        // Act
        cache.Store(newSnapshot);

        // Assert
        Assert.AreSame(newSnapshot, cache.Get("search-new"));
        Assert.IsLessThan(Capacity, CountStoredSnapshots(cache, searchIds));
    }

    [TestMethod]
    public void Store_WhenManySnapshotsAreStored_NeverExceedsCapacityAndKeepsLatest()
    {
        // Arrange
        using FolderSearchCache cache = new();
        var searchIds = CreateSearchIds(Capacity * 5);

        // Act
        foreach (var searchId in searchIds)
        {
            cache.Store(CreateSnapshot(searchId));
        }

        // Assert
        Assert.IsLessThanOrEqualTo(Capacity, CountStoredSnapshots(cache, searchIds));
        Assert.IsNotNull(cache.Get(searchIds[^1]));
    }

    [TestMethod]
    public async Task Store_WhenSnapshotsAreStoredAndReadConcurrently_NeverExceedsCapacityAndKeepsWorking()
    {
        // Arrange
        using FolderSearchCache cache = new();
        var searchIds = CreateSearchIds(Capacity * 10);
        SearchResultSnapshot lastSnapshot = CreateSnapshot("search-last");

        // Act
        await Task.WhenAll(searchIds.Select(searchId => Task.Run(() =>
        {
            cache.Store(CreateSnapshot(searchId));
            _ = cache.Get(searchId);
        })));
        cache.Store(lastSnapshot);

        // Assert
        Assert.IsLessThanOrEqualTo(Capacity, CountStoredSnapshots(cache, [.. searchIds, lastSnapshot.SearchId]));
        Assert.AreSame(lastSnapshot, cache.Get(lastSnapshot.SearchId));
    }

    private static SearchResultSnapshot CreateSnapshot(string searchId, int pageSize = 20) =>
        new(searchId, [], [], [], Truncated: false, Complete: true, pageSize, MaxTextLength: null);

    private static string[] CreateSearchIds(int count) =>
        [.. Enumerable.Range(1, count).Select(index => $"search-{index}")];

    private static int CountStoredSnapshots(FolderSearchCache cache, IEnumerable<string> searchIds) =>
        searchIds.Count(searchId => cache.Get(searchId) is not null);
}
