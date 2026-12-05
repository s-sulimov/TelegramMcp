namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using TL;

[TestClass]
public sealed class MessageLinkExtractorTests
{
    [TestMethod]
    public void ExtractsUrlEntityUsingUtf16Offsets()
    {
        var text = "😀 example.com";
        MessageEntity[] entities =
        [
            new MessageEntityUrl
            {
                offset = 3,
                length = "example.com".Length,
            },
        ];

        IReadOnlyList<string> links = MessageLinkExtractor.Extract(text, entities);

        Assert.AreEqual("https://example.com/", links.Single());
    }

    [TestMethod]
    public void ExtractsTextUrlFromEntityField()
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl
            {
                offset = 0,
                length = 4,
                url = "https://example.com/path",
            },
        ];

        IReadOnlyList<string> links = MessageLinkExtractor.Extract("link", entities);

        Assert.AreEqual("https://example.com/path", links.Single());
    }

    [TestMethod]
    public void DeduplicatesEntityAndWebPageLinks()
    {
        var text = "https://example.com";
        MessageEntity[] entities =
        [
            new MessageEntityUrl { offset = 0, length = text.Length },
        ];

        IReadOnlyList<string> links = MessageLinkExtractor.Extract(text, entities, "https://example.com");

        Assert.AreEqual(1, links.Count);
    }
}
