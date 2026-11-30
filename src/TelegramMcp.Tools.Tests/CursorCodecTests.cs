
namespace Sulimov.TelegramMcp.Tools.Tests;

[TestClass]
public sealed class CursorCodecTests
{
    [TestMethod]
    public void CursorRoundTrips()
    {
        var cursor = CursorCodec.Encode("id", 40);
        Assert.IsTrue(CursorCodec.TryDecode(cursor, out var searchId, out var offset));
        Assert.AreEqual("id", searchId);
        Assert.AreEqual(40, offset);
    }

    [TestMethod]
    public void TruncateDoesNotSplitSurrogatePair()
    {
        var text = "a😀b";
        Assert.AreEqual("a", TelegramTools.TruncateUtf16(text, 2));
    }

    [TestMethod]
    [DataRow("not-base64!")]
    [DataRow("aWQ6LTE")]
    public void RejectsInvalidCursors(string cursor) => Assert.IsFalse(CursorCodec.TryDecode(cursor, out _, out _));
}
