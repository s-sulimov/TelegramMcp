namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using TL;

[TestClass]
public sealed class MessageLinkHelperTests
{
    [TestMethod]
    public void BuildMessageLink_WhenUsernameIsSet_ReturnsPublicLink() =>
        Assert.AreEqual("https://t.me/channel/123", MessageLinkHelper.BuildMessageLink("channel", 1, 123));

    [TestMethod]
    public void BuildMessageLink_WhenUsernameAndTopicAreSet_ReturnsPublicTopicLink() =>
        Assert.AreEqual("https://t.me/channel/7/123", MessageLinkHelper.BuildMessageLink("channel", 1, 123, 7));

    [TestMethod]
    [DataRow("@channel")]
    [DataRow(" channel ")]
    [DataRow(" @channel ")]
    public void BuildMessageLink_WhenUsernameHasAtSignOrSpaces_NormalizesUsername(string username) =>
        Assert.AreEqual("https://t.me/channel/123", MessageLinkHelper.BuildMessageLink(username, 1, 123));

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void BuildMessageLink_WhenUsernameIsBlank_ReturnsPrivateLink(string? username) =>
        Assert.AreEqual("https://t.me/c/42/123", MessageLinkHelper.BuildMessageLink(username, 42, 123));

    [TestMethod]
    public void BuildMessageLink_WhenChannelHasNoUsernameAndTopicIsSet_ReturnsPrivateTopicLink() =>
        Assert.AreEqual("https://t.me/c/42/7/123", MessageLinkHelper.BuildMessageLink(null, 42, 123, 7));

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void BuildMessageLink_WhenTopicIdIsNotPositive_ReturnsLinkWithoutTopic(int topicId) =>
        Assert.AreEqual("https://t.me/channel/123", MessageLinkHelper.BuildMessageLink("channel", 1, 123, topicId));

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void BuildMessageLink_WhenMessageIdIsNotPositive_ReturnsNull(int messageId) =>
        Assert.IsNull(MessageLinkHelper.BuildMessageLink("channel", 1, messageId));

    [TestMethod]
    public void BuildMessageLink_WhenUsernameIsBlankAndChannelIdIsZero_ReturnsNull() =>
        Assert.IsNull(MessageLinkHelper.BuildMessageLink(null, 0, 123));

    [TestMethod]
    public void ExtractUrls_WhenUrlEntityFollowsSurrogatePair_UsesUtf16Offsets()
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
    public void ExtractUrls_WhenTextUrlEntityIsPresent_ReturnsEntityUrl()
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
    public void ExtractUrls_WhenEntityAndWebPageHaveSameUrl_ReturnsItOnce()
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
    public void ExtractUrls_WhenWebPageAndEntityLinksDiffer_ReturnsWebPageLinkFirst()
    {
        string[] expectedLinks = ["https://example.com/preview", "https://example.com/entity"];
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "https://example.com/entity" },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities, "https://example.com/preview");

        CollectionAssert.AreEqual(expectedLinks, links.ToArray());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void ExtractUrls_WhenMessageTextIsEmpty_ReturnsOnlyWebPageUrl(string? messageText)
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "https://example.com/entity" },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls(messageText, entities, "https://example.com/preview");

        Assert.AreEqual("https://example.com/preview", links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenEntitiesAreNull_ReturnsOnlyWebPageUrl()
    {
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("https://example.com/text", null, "https://example.com/preview");

        Assert.AreEqual("https://example.com/preview", links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenEntityIsNotLink_IgnoresIt()
    {
        MessageEntity[] entities =
        [
            new MessageEntityBold { offset = 0, length = 11 },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("example.com", entities);

        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    [DataRow(-1, 5)]
    [DataRow(0, 0)]
    [DataRow(0, -1)]
    [DataRow(11, 5)]
    [DataRow(100, 5)]
    public void ExtractUrls_WhenUrlEntityRangeIsInvalid_IgnoresIt(int offset, int length)
    {
        MessageEntity[] entities =
        [
            new MessageEntityUrl { offset = offset, length = length },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("example.com", entities);

        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlEntityExceedsText_TruncatesItAtTextEnd()
    {
        MessageEntity[] entities =
        [
            new MessageEntityUrl { offset = 4, length = 100 },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("see example.com", entities);

        Assert.AreEqual("https://example.com/", links.Single());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public void ExtractUrls_WhenTextUrlIsBlank_IgnoresIt(string url)
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlHasSurroundingSpaces_TrimsIt()
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = " https://example.com/path " },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        Assert.AreEqual("https://example.com/path", links.Single());
    }

    [TestMethod]
    [DataRow("mailto:user@example.com")]
    [DataRow("ftp://example.com/file")]
    [DataRow("tg://resolve?domain=channel")]
    public void ExtractUrls_WhenUrlSchemeIsNotHttp_IgnoresIt(string url)
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlSchemeIsHttp_ReturnsIt()
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "http://example.com/path" },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        Assert.AreEqual("http://example.com/path", links.Single());
    }

    [TestMethod]
    [DataRow("mailto:user@example.com:99999")]
    [DataRow("mailto:user@@example.com")]
    public void ExtractUrls_WhenMailtoUrlCannotBeParsed_IgnoresIt(string url)
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlsDifferOnlyByPathCase_ReturnsBoth()
    {
        string[] expectedLinks = ["https://example.com/Path", "https://example.com/path"];
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = expectedLinks[1] },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities, expectedLinks[0]);

        CollectionAssert.AreEqual(expectedLinks, links.ToArray());
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlsDifferOnlyByHostCase_ReturnsItOnce()
    {
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "https://example.com/path" },
        ];

        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities, "https://EXAMPLE.com/path");

        Assert.AreEqual("https://example.com/path", links.Single());
    }

    [TestMethod]
    public void GetWebPageUrl_WhenMediaIsWebPage_ReturnsPreviewUrl()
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
    public void GetWebPageUrl_WhenWebPageIsNotLoaded_ReturnsNull()
    {
        MessageMediaWebPage media = new() { webpage = new WebPagePending() };

        var url = MessageLinkHelper.GetWebPageUrl(media);

        Assert.IsNull(url);
    }

    [TestMethod]
    public void GetWebPageUrl_WhenMediaIsNotWebPage_ReturnsNull()
    {
        var url = MessageLinkHelper.GetWebPageUrl(new MessageMediaUnsupported());

        Assert.IsNull(url);
    }

    [TestMethod]
    public void GetWebPageUrl_WhenMediaIsNull_ReturnsNull() =>
        Assert.IsNull(MessageLinkHelper.GetWebPageUrl(null));
}
