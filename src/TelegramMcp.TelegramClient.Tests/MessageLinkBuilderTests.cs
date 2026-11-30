
namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class MessageLinkBuilderTests
{
    [TestMethod]
    public void BuildsPublicLink() => Assert.AreEqual("https://t.me/channel/123", MessageLinkBuilder.Build("channel", 1, 123));

    [TestMethod]
    public void BuildsForumTopicLink() => Assert.AreEqual("https://t.me/c/42/7/123", MessageLinkBuilder.Build(null, 42, 123, 7));
}
