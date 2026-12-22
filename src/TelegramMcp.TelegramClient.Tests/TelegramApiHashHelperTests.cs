namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class TelegramApiHashHelperTests
{
    private const string ValidApiHash = "0123456789abcdef0123456789ABCDEF";

    [TestMethod]
    public void Normalize_WhenHashIsValidWithSurroundingWhitespace_ReturnsTrimmedHash()
    {
        // Act
        var normalized = TelegramApiHashHelper.Normalize($" \t{ValidApiHash}\r\n");

        // Assert
        Assert.AreEqual(ValidApiHash, normalized);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    [DataRow("0000000000000000000000000000000 ")]
    public void Normalize_WhenHashIsInvalid_ReturnsNull(string? apiHash)
    {
        // Act
        var normalized = TelegramApiHashHelper.Normalize(apiHash);

        // Assert
        Assert.IsNull(normalized);
    }
}
