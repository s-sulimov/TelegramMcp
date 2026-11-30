namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class SearchResultAccumulatorTests
{
    private static readonly string[] NewestFirstLinks = ["newer", "older"];
    private static readonly string[] TopTwoNewestLinks = ["newest", "newer"];

    [TestMethod]
    public void KeepsNewestResultsAndMarksOnlyOverflowAsTruncated()
    {
        SearchResultAccumulator results = new(2);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        results.TryAdd(1, 1, CreateMessage("older", now.AddMinutes(-2)));
        results.TryAdd(1, 2, CreateMessage("newer", now));

        Assert.IsFalse(results.Truncated);
        CollectionAssert.AreEqual(
            NewestFirstLinks,
            results.GetOrdered().Select(message => message.Link).ToArray());

        results.TryAdd(1, 3, CreateMessage("newest", now.AddMinutes(1)));

        Assert.IsTrue(results.Truncated);
        CollectionAssert.AreEqual(
            TopTwoNewestLinks,
            results.GetOrdered().Select(message => message.Link).ToArray());
    }

    [TestMethod]
    public void DuplicateDoesNotCauseTruncation()
    {
        SearchResultAccumulator results = new(1);
        FoundMessage message = CreateMessage("same", DateTimeOffset.UtcNow);

        results.TryAdd(1, 1, message);
        results.TryAdd(1, 1, message);

        Assert.IsFalse(results.Truncated);
        Assert.AreEqual(1, results.GetOrdered().Length);
    }

    private static FoundMessage CreateMessage(string link, DateTimeOffset date) =>
        new(link, "chat", date, "text", []);
}
