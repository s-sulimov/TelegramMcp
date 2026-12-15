namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class TelegramApiHashHelperTests
{
    private const string ValidApiHash = "0123456789abcdef0123456789ABCDEF";

    [TestMethod]
    public void NormalizeReturnsTrimmedValidHash()
    {
        var normalized = TelegramApiHashHelper.Normalize($" \t{ValidApiHash}\r\n");

        Assert.AreEqual(ValidApiHash, normalized);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    [DataRow("0000000000000000000000000000000 ")]
    public void NormalizeRejectsInvalidHash(string? apiHash)
    {
        var normalized = TelegramApiHashHelper.Normalize(apiHash);

        Assert.IsNull(normalized);
    }
}
