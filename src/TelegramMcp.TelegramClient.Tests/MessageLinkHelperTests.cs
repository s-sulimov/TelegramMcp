namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using TL;

[TestClass]
public sealed class MessageLinkHelperTests
{
    [TestMethod]
    public void BuildsPublicLink() =>
        Assert.AreEqual("https://t.me/channel/123", MessageLinkHelper.BuildMessageLink("channel", 1, 123));

    [TestMethod]
    public void BuildsForumTopicLink() =>
        Assert.AreEqual("https://t.me/c/42/7/123", MessageLinkHelper.BuildMessageLink(null, 42, 123, 7));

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

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls(text, entities);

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

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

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

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls(text, entities, "https://example.com");

        Assert.AreEqual(1, links.Count);
    }

    [TestMethod]
    public void GetWebPageUrlReturnsPreviewUrl()
    {
        MessageMediaWebPage media = new()
        {
            webpage = new WebPage
            {
                url = "https://example.com/preview",
            },
        };

        var url = MessageLinkHelper.GetWebPageUrl(media);

        Assert.AreEqual("https://example.com/preview", url);
    }

    [TestMethod]
    public void GetWebPageUrlReturnsNullForOtherMedia()
    {
        var url = MessageLinkHelper.GetWebPageUrl(new MessageMediaUnsupported());

        Assert.IsNull(url);
    }
}
