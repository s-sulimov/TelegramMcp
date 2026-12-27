namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using TL;

[TestClass]
public sealed class MessageLinkHelperTests
{
    [TestMethod]
    public void BuildMessageLink_WhenUsernameIsSet_ReturnsPublicLink()
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink("channel", 1, 123);

        // Assert
        Assert.AreEqual("https://t.me/channel/123", link);
    }

    [TestMethod]
    public void BuildMessageLink_WhenUsernameAndTopicAreSet_ReturnsPublicTopicLink()
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink("channel", 1, 123, 7);

        // Assert
        Assert.AreEqual("https://t.me/channel/7/123", link);
    }

    [TestMethod]
    [DataRow("@channel")]
    [DataRow(" channel ")]
    [DataRow(" @channel ")]
    public void BuildMessageLink_WhenUsernameHasAtSignOrSpaces_NormalizesUsername(string username)
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink(username, 1, 123);

        // Assert
        Assert.AreEqual("https://t.me/channel/123", link);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void BuildMessageLink_WhenUsernameIsBlank_ReturnsPrivateLink(string? username)
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink(username, 42, 123);

        // Assert
        Assert.AreEqual("https://t.me/c/42/123", link);
    }

    [TestMethod]
    public void BuildMessageLink_WhenChannelHasNoUsernameAndTopicIsSet_ReturnsPrivateTopicLink()
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink(null, 42, 123, 7);

        // Assert
        Assert.AreEqual("https://t.me/c/42/7/123", link);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void BuildMessageLink_WhenTopicIdIsNotPositive_ReturnsLinkWithoutTopic(int topicId)
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink("channel", 1, 123, topicId);

        // Assert
        Assert.AreEqual("https://t.me/channel/123", link);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void BuildMessageLink_WhenMessageIdIsNotPositive_ReturnsNull(int messageId)
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink("channel", 1, messageId);

        // Assert
        Assert.IsNull(link);
    }

    [TestMethod]
    public void BuildMessageLink_WhenUsernameIsBlankAndChannelIdIsZero_ReturnsNull()
    {
        // Act
        var link = MessageLinkHelper.BuildMessageLink(null, 0, 123);

        // Assert
        Assert.IsNull(link);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlEntityFollowsSurrogatePair_UsesUtf16Offsets()
    {
        // Arrange
        var text = "😀 example.com";
        MessageEntity[] entities =
        [
            new MessageEntityUrl
            {
                offset = 3,
                length = "example.com".Length,
            },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls(text, entities);

        // Assert
        Assert.AreEqual("https://example.com/", links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenTextUrlEntityIsPresent_ReturnsEntityUrl()
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl
            {
                offset = 0,
                length = 4,
                url = "https://example.com/path",
            },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual("https://example.com/path", links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenEntityAndWebPageHaveSameUrl_ReturnsItOnce()
    {
        // Arrange
        var text = "https://example.com";
        MessageEntity[] entities =
        [
            new MessageEntityUrl { offset = 0, length = text.Length },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls(text, entities, "https://example.com");

        // Assert
        Assert.AreEqual(1, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenWebPageAndEntityLinksDiffer_ReturnsWebPageLinkFirst()
    {
        // Arrange
        string[] expectedLinks = ["https://example.com/preview", "https://example.com/entity"];
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "https://example.com/entity" },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities, "https://example.com/preview");

        // Assert
        CollectionAssert.AreEqual(expectedLinks, links.ToArray());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void ExtractUrls_WhenMessageTextIsEmpty_ReturnsOnlyWebPageUrl(string? messageText)
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "https://example.com/entity" },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls(messageText, entities, "https://example.com/preview");

        // Assert
        Assert.AreEqual("https://example.com/preview", links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenEntitiesAreNull_ReturnsOnlyWebPageUrl()
    {
        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("https://example.com/text", null, "https://example.com/preview");

        // Assert
        Assert.AreEqual("https://example.com/preview", links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenEntityIsNotLink_IgnoresIt()
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityBold { offset = 0, length = 11 },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("example.com", entities);

        // Assert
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
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityUrl { offset = offset, length = length },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("example.com", entities);

        // Assert
        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlEntityExceedsText_TruncatesItAtTextEnd()
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityUrl { offset = 4, length = 100 },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("see example.com", entities);

        // Assert
        Assert.AreEqual("https://example.com/", links.Single());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    public void ExtractUrls_WhenTextUrlIsBlank_IgnoresIt(string url)
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlHasSurroundingSpaces_TrimsIt()
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = " https://example.com/path " },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual("https://example.com/path", links.Single());
    }

    [TestMethod]
    [DataRow("mailto:user@example.com")]
    [DataRow("ftp://example.com/file")]
    [DataRow("tg://resolve?domain=channel")]
    [DataRow("tel:12345")]
    public void ExtractUrls_WhenUrlSchemeIsNotHttp_IgnoresIt(string url)
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    [DataRow("example.com/x", "https://example.com/x")]
    [DataRow("example.com:8080/x", "https://example.com:8080/x")]
    [DataRow("example.com:8080", "https://example.com:8080/")]
    public void ExtractUrls_WhenUrlHasNoScheme_AddsHttps(string url, string expectedLink)
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual(expectedLink, links.Single());
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlSchemeIsHttp_ReturnsIt()
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "http://example.com/path" },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual("http://example.com/path", links.Single());
    }

    [TestMethod]
    [DataRow("mailto:user@example.com:99999")]
    [DataRow("mailto:user@@example.com")]
    public void ExtractUrls_WhenMailtoUrlCannotBeParsed_IgnoresIt(string url)
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = url },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities);

        // Assert
        Assert.AreEqual(0, links.Count);
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlsDifferOnlyByPathCase_ReturnsBoth()
    {
        // Arrange
        string[] expectedLinks = ["https://example.com/Path", "https://example.com/path"];
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = expectedLinks[1] },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities, expectedLinks[0]);

        // Assert
        CollectionAssert.AreEqual(expectedLinks, links.ToArray());
    }

    [TestMethod]
    public void ExtractUrls_WhenUrlsDifferOnlyByHostCase_ReturnsItOnce()
    {
        // Arrange
        MessageEntity[] entities =
        [
            new MessageEntityTextUrl { offset = 0, length = 4, url = "https://example.com/path" },
        ];

        // Act
        IReadOnlyList<string> links = MessageLinkHelper.ExtractUrls("link", entities, "https://EXAMPLE.com/path");

        // Assert
        Assert.AreEqual("https://example.com/path", links.Single());
    }

    [TestMethod]
    public void GetWebPageUrl_WhenMediaIsWebPage_ReturnsPreviewUrl()
    {
        // Arrange
        MessageMediaWebPage media = new()
        {
            webpage = new WebPage
            {
                url = "https://example.com/preview",
            },
        };

        // Act
        var url = MessageLinkHelper.GetWebPageUrl(media);

        // Assert
        Assert.AreEqual("https://example.com/preview", url);
    }

    [TestMethod]
    public void GetWebPageUrl_WhenWebPageIsNotLoaded_ReturnsNull()
    {
        // Arrange
        MessageMediaWebPage media = new() { webpage = new WebPagePending() };

        // Act
        var url = MessageLinkHelper.GetWebPageUrl(media);

        // Assert
        Assert.IsNull(url);
    }

    [TestMethod]
    public void GetWebPageUrl_WhenMediaIsNotWebPage_ReturnsNull()
    {
        // Act
        var url = MessageLinkHelper.GetWebPageUrl(new MessageMediaUnsupported());

        // Assert
        Assert.IsNull(url);
    }

    [TestMethod]
    public void GetWebPageUrl_WhenMediaIsNull_ReturnsNull()
    {
        // Act
        var url = MessageLinkHelper.GetWebPageUrl(null);

        // Assert
        Assert.IsNull(url);
    }
}
