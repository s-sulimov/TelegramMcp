namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using System.Collections;
using System.Reflection;
using TL;
using WTelegram;

[TestClass]
public sealed class TelegramClientWrapperTests
{
    private const string ValidApiId = "123";
    private const string ValidApiHash = "00000000000000000000000000000000";

    private string sessionPath = string.Empty;

    [TestInitialize]
    public void CreateSessionPath() =>
        this.sessionPath = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");

    [TestCleanup]
    public void DeleteSessionFile() => File.Delete(this.sessionPath);

    [TestMethod]
    public void ValidateSettings_WhenSessionFileIsMissing_ReturnsSessionNotFoundWithoutCreatingFile()
    {
        // Arrange
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act
        (TelegramSettingsError error, _) = telegramClient.ValidateSettings();

        // Assert
        Assert.AreEqual(TelegramSettingsError.SessionNotFound, error);
        Assert.IsFalse(File.Exists(this.sessionPath));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("abc")]
    public void ValidateSettings_WhenApiIdIsNotPositiveNumber_ReturnsInvalidConfigurationWithoutLockingSession(string apiId)
    {
        // Arrange
        this.CreateEmptySessionFile();
        using TelegramClientWrapper telegramClient = this.CreateWrapper(apiId: apiId);

        // Act
        (TelegramSettingsError error, var description) = telegramClient.ValidateSettings();

        // Assert
        Assert.AreEqual(TelegramSettingsError.InvalidConfiguration, error);
        StringAssert.Contains(description!, "ApiId");
        this.AssertSessionIsNotLocked();
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    [DataRow("0000000000000000 0000000000000000")]
    public void ValidateSettings_WhenApiHashIsInvalid_ReturnsInvalidConfigurationWithoutLockingSession(string apiHash)
    {
        // Arrange
        this.CreateEmptySessionFile();
        using TelegramClientWrapper telegramClient = this.CreateWrapper(apiHash: apiHash);

        // Act
        (TelegramSettingsError firstError, var description) = telegramClient.ValidateSettings();
        (TelegramSettingsError secondError, _) = telegramClient.ValidateSettings();

        // Assert
        Assert.AreEqual(TelegramSettingsError.InvalidConfiguration, firstError);
        Assert.AreEqual(TelegramSettingsError.InvalidConfiguration, secondError);
        StringAssert.Contains(description!, "ApiHash");
        this.AssertSessionIsNotLocked();
    }

    [TestMethod]
    public void ValidateSettings_WhenSettingsAreValid_ReturnsNone()
    {
        // Arrange
        this.CreateEmptySessionFile();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act
        (TelegramSettingsError error, var description) = telegramClient.ValidateSettings();

        // Assert
        Assert.AreEqual(TelegramSettingsError.None, error);
        Assert.IsNull(description);
    }

    [TestMethod]
    public void IsAuthorized_WhenSessionHasNoAuthorizedUser_ReturnsFalseAndReleasesSession()
    {
        // Arrange
        this.CreateUnauthorizedSession();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act
        var firstResult = telegramClient.IsAuthorized();
        var secondResult = telegramClient.IsAuthorized();

        // Assert
        Assert.IsFalse(firstResult);
        Assert.IsFalse(secondResult);
        this.AssertSessionIsNotLocked();
    }

    [TestMethod]
    public void IsAuthorized_WhenApiHashHasSurroundingWhitespace_CreatesClientWithTrimmedHash()
    {
        // Arrange
        this.CreateUnauthorizedSession();
        using TelegramClientWrapper telegramClient = this.CreateWrapper(apiHash: $" \t{ValidApiHash}\r\n");

        // Act
        var authorized = telegramClient.IsAuthorized();

        // Assert
        // WTelegramClient reads the session with the hash as a hexadecimal key, so an untrimmed hash throws instead of returning a result.
        Assert.IsFalse(authorized);
        this.AssertSessionIsNotLocked();
    }

    [TestMethod]
    public void IsAuthorized_WhenSessionIsLockedByAnotherProcess_ThrowsIOException()
    {
        // Arrange
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows sharing violations are required for this test.");
        }

        using FileStream lockedSession = new(this.sessionPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act & Assert
        Assert.ThrowsExactly<IOException>(() => telegramClient.IsAuthorized());
    }

    [TestMethod]
    public async Task ConnectAsync_WhenSessionHasNoAuthorizedUser_ThrowsInvalidOperation()
    {
        // Arrange
        this.CreateUnauthorizedSession();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act & Assert
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(telegramClient.ConnectAsync);
    }

    [TestMethod]
    public async Task GetDialogFiltersAsync_WhenConnectionFailed_ReportsConnectionFailure()
    {
        // Arrange
        this.CreateAuthorizedSessionWithInvalidAddress();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();
        FormatException connectionFailure = await Assert.ThrowsExactlyAsync<FormatException>(telegramClient.ConnectAsync);

        // Act
        FormatException requestFailure = await Assert.ThrowsExactlyAsync<FormatException>(telegramClient.GetDialogFiltersAsync);

        // Assert
        Assert.AreSame(connectionFailure, requestFailure);
    }

    [TestMethod]
    public async Task SearchMessagesAsync_WhenConnectionFailed_ReportsConnectionFailure()
    {
        // Arrange
        this.CreateAuthorizedSessionWithInvalidAddress();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();
        FormatException connectionFailure = await Assert.ThrowsExactlyAsync<FormatException>(telegramClient.ConnectAsync);

        // Act
        FormatException requestFailure = await Assert.ThrowsExactlyAsync<FormatException>(() => telegramClient.SearchMessagesAsync(
            new InputPeerChannel(1, 0), "word", DateTime.UnixEpoch, DateTime.UtcNow, 0, 100));

        // Assert
        Assert.AreSame(connectionFailure, requestFailure);
    }

    [TestMethod]
    public async Task GetDialogFiltersAsync_WhenSessionHasNoAuthorizedUser_ThrowsInvalidOperation()
    {
        // Arrange
        this.CreateUnauthorizedSession();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act & Assert
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(telegramClient.GetDialogFiltersAsync);
    }

    [TestMethod]
    public async Task SearchMessagesAsync_WhenSessionHasNoAuthorizedUser_ThrowsInvalidOperation()
    {
        // Arrange
        this.CreateUnauthorizedSession();
        using TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act & Assert
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => telegramClient.SearchMessagesAsync(
            new InputPeerChannel(1, 0), "word", DateTime.UnixEpoch, DateTime.UtcNow, 0, 100));
    }

    [TestMethod]
    public void Dispose_WhenClientWasNotCreated_DoesNotOpenSession()
    {
        // Arrange
        using FileStream lockedSession = new(this.sessionPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        TelegramClientWrapper telegramClient = this.CreateWrapper();

        // Act
        telegramClient.Dispose();

        // Assert
        Assert.IsTrue(lockedSession.CanWrite);
    }

    [TestMethod]
    public void Dispose_WhenCalledTwice_DoesNotThrow()
    {
        // Arrange
        this.CreateUnauthorizedSession();
        TelegramClientWrapper telegramClient = this.CreateWrapper();
        telegramClient.IsAuthorized();

        // Act
        telegramClient.Dispose();
        telegramClient.Dispose();

        // Assert
        Assert.IsFalse(telegramClient.IsAuthorized());
        this.AssertSessionIsNotLocked();
    }

    private TelegramClientWrapper CreateWrapper(string apiId = ValidApiId, string apiHash = ValidApiHash) =>
        new(new TelegramClientOptions { ApiId = apiId, ApiHash = apiHash, MaxParallelSearches = 1 }, this.sessionPath);

    private void CreateEmptySessionFile()
    {
        using (File.Create(this.sessionPath))
        {
        }
    }

    private void CreateUnauthorizedSession()
    {
        using Client client = this.CreateClient();
        Assert.AreEqual(0L, client.UserId);
    }

    /// <summary>
    /// Creates a session that has a user, but whose server address cannot be parsed, so a connection fails before it reaches the network.
    /// WTelegramClient fills the session only after a real login, so the test writes its private data.
    /// </summary>
    private void CreateAuthorizedSessionWithInvalidAddress()
    {
        const int dataCenterId = 1;
        using Client client = this.CreateClient();
        var session = typeof(Client).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(client)!;
        Type sessionType = session.GetType();
        FieldInfo dataCentersField = sessionType.GetField("DCSessions")!;
        Type dataCenterType = dataCentersField.FieldType.GetGenericArguments()[1];
        var dataCenter = Activator.CreateInstance(dataCenterType)!;
        dataCenterType.GetField("AuthKey")!.SetValue(dataCenter, new byte[256]);
        dataCenterType.GetField("DataCenter")!.SetValue(dataCenter, new DcOption { id = dataCenterId, ip_address = "invalid", port = 443 });
        ((IDictionary)dataCentersField.GetValue(session)!).Add(dataCenterId, dataCenter);
        sessionType.GetField("MainDC")!.SetValue(session, dataCenterId);
        sessionType.GetField("UserId")!.SetValue(session, 1L);
        sessionType.GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(session, null);
    }

    private Client CreateClient() => new(requestedValue => requestedValue switch
    {
        TelegramConstants.ApiIdKey => ValidApiId,
        TelegramConstants.ApiHashKey => ValidApiHash,
        TelegramConstants.SessionPathNameKey => this.sessionPath,
        _ => null,
    });

    private void AssertSessionIsNotLocked()
    {
        using FileStream session = new(this.sessionPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }
}
