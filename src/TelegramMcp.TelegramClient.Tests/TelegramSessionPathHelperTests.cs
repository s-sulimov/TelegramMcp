namespace Sulimov.TelegramMcp.TelegramClient.Tests;

[TestClass]
public sealed class TelegramSessionPathHelperTests
{
    [TestMethod]
    public void Resolve_WhenPathIsNotConfigured_ReturnsSessionFileNextToApplication()
    {
        // Act
        var sessionPathName = TelegramSessionPathHelper.Resolve(null);

        // Assert
        Assert.AreEqual(Path.Combine(AppContext.BaseDirectory, "telegram.session"), sessionPathName);
    }

    [TestMethod]
    [DataRow("custom.session")]
    [DataRow("sessions/telegram.session")]
    [DataRow("C:/sessions/telegram.session")]
    public void Resolve_WhenPathIsConfigured_ReturnsItUnchanged(string configuredPathName)
    {
        // Act
        var sessionPathName = TelegramSessionPathHelper.Resolve(configuredPathName);

        // Assert
        Assert.AreEqual(configuredPathName, sessionPathName);
    }
}
