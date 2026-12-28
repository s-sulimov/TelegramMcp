namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using NSubstitute;
using TL;
using WTelegram;

[TestClass]
public sealed class AuthorizationServiceTests
{
    private const string ApiId = "123";
    private const string ApiHash = "0123456789abcdef0123456789ABCDEF";
    private const string PhoneNumber = "+10000000000";

    [TestMethod]
    [DataRow("")]
    [DataRow("abc")]
    [DataRow("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public async Task AuthorizeAsync_WhenApiHashIsInvalid_ReturnsErrorWithoutLogin(string apiHash)
    {
        // Arrange
        ITelegramAuthorizationClientWrapper telegramClient = Substitute.For<ITelegramAuthorizationClientWrapper>();
        AuthorizationService service = new(telegramClient);

        // Act
        var result = await service.AuthorizeAsync(ApiId, apiHash, PhoneNumber);

        // Assert
        Assert.AreEqual("Error: Telegram ApiHash must contain exactly 32 hexadecimal characters.", result);
        await telegramClient.DidNotReceive().LoginAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task AuthorizeAsync_WhenApiHashHasSurroundingWhitespace_LogsInWithNormalizedHash()
    {
        // Arrange
        ITelegramAuthorizationClientWrapper telegramClient = Substitute.For<ITelegramAuthorizationClientWrapper>();
        telegramClient.LoginAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(new User { id = 1 });
        AuthorizationService service = new(telegramClient);

        // Act
        await service.AuthorizeAsync(ApiId, $" {ApiHash}\t", PhoneNumber);

        // Assert
        await telegramClient.Received(1).LoginAsync(ApiId, ApiHash, PhoneNumber);
    }

    [TestMethod]
    public async Task AuthorizeAsync_WhenLoginSucceeds_ReturnsAuthorizedUser()
    {
        // Arrange
        User user = new() { id = 42, first_name = "Test", username = "test_user" };
        ITelegramAuthorizationClientWrapper telegramClient = Substitute.For<ITelegramAuthorizationClientWrapper>();
        telegramClient.LoginAsync(ApiId, ApiHash, PhoneNumber).Returns(user);
        AuthorizationService service = new(telegramClient);

        // Act
        var result = await service.AuthorizeAsync(ApiId, ApiHash, PhoneNumber);

        // Assert
        Assert.AreEqual($"Authorized as {user}.", result);
    }

    [TestMethod]
    public async Task AuthorizeAsync_WhenTelegramRejectsLogin_ReturnsTelegramError()
    {
        // Arrange
        ITelegramAuthorizationClientWrapper telegramClient = Substitute.For<ITelegramAuthorizationClientWrapper>();
        telegramClient.LoginAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromException<User>(new RpcException(400, "PHONE_NUMBER_INVALID", 0)));
        AuthorizationService service = new(telegramClient);

        // Act
        var result = await service.AuthorizeAsync(ApiId, ApiHash, PhoneNumber);

        // Assert
        Assert.AreEqual("Error: PHONE_NUMBER_INVALID", result);
    }

    [TestMethod]
    [DataRow(typeof(WTException))]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task AuthorizeAsync_WhenLoginThrows_ReturnsErrorWithExceptionMessage(Type exceptionType)
    {
        // Arrange
        var exception = (Exception)Activator.CreateInstance(exceptionType, "login failed")!;
        ITelegramAuthorizationClientWrapper telegramClient = Substitute.For<ITelegramAuthorizationClientWrapper>();
        telegramClient.LoginAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromException<User>(exception));
        AuthorizationService service = new(telegramClient);

        // Act
        var result = await service.AuthorizeAsync(ApiId, ApiHash, PhoneNumber);

        // Assert
        Assert.AreEqual("Error: login failed", result);
    }
}
