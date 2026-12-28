namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using NSubstitute;
using Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;
using Sulimov.TelegramMcp.TelegramClient;
using TL;

[TestClass]
public sealed class AuthCommandTests
{
    [TestMethod]
    public async Task ExecuteAsync_WhenArgumentsAreValid_LogsInThroughAuthorizationWrapper()
    {
        // Arrange
        const string apiId = "12345";
        const string apiHash = "0123456789abcdef0123456789abcdef";
        const string phoneNumber = "+10000000000";
        const string userFirstName = "Alice";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpSuccessfulLogin(telegramClient, userFirstName));

        // Act
        CliRunResult result = await cli.RunAsync("--auth", "--api-id", apiId, "--api-hash", $" {apiHash} ", "--phone", phoneNumber);

        // Assert
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        MockCall loginCall = cli.ReadMockCalls().Single();
        Assert.AreEqual(nameof(ITelegramAuthorizationClientWrapper.LoginAsync), loginCall.MethodName);
        CollectionAssert.AreEqual(new[] { apiId, apiHash, phoneNumber }, loginCall.Arguments.ToArray());
        StringAssert.Contains(result.StandardError, $"Authorized as {userFirstName}");
        Assert.AreEqual(string.Empty, result.StandardOutput);
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCredentialsAreInEnvironmentVariables_LogsInWithThem()
    {
        // Arrange
        const string apiId = "67890";
        const string apiHash = "fedcba9876543210fedcba9876543210";
        const string phoneNumber = "+20000000000";
        const string userFirstName = "Bob";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpSuccessfulLogin(telegramClient, userFirstName));
        cli.SetEnvironmentVariable("Telegram__ApiId", apiId);
        cli.SetEnvironmentVariable("Telegram__ApiHash", apiHash);
        cli.SetEnvironmentVariable("Telegram__Phone", phoneNumber);

        // Act
        CliRunResult result = await cli.RunAsync("--auth");

        // Assert
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(new[] { apiId, apiHash, phoneNumber }, cli.ReadMockCalls().Single().Arguments.ToArray());
        StringAssert.Contains(result.StandardError, $"Authorized as {userFirstName}");
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCredentialsAreInAppSettings_LogsInWithThem()
    {
        // Arrange
        const string apiId = "13579";
        const string apiHash = "00112233445566778899aabbccddeeff";
        const string phoneNumber = "+30000000000";
        const string userFirstName = "Carol";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpSuccessfulLogin(telegramClient, userFirstName));
        cli.WriteAppSettings(new { Telegram = new { ApiId = apiId, ApiHash = apiHash, Phone = phoneNumber } });

        // Act
        CliRunResult result = await cli.RunAsync("--auth");

        // Assert
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(new[] { apiId, apiHash, phoneNumber }, cli.ReadMockCalls().Single().Arguments.ToArray());
        StringAssert.Contains(result.StandardError, $"Authorized as {userFirstName}");
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCredentialsAreInArgumentsAndEnvironmentVariables_PrefersArguments()
    {
        // Arrange
        const string apiId = "67890";
        const string apiHash = "0123456789abcdef0123456789abcdef";
        const string phoneNumber = "+10000000000";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpSuccessfulLogin(telegramClient, "Alice"));
        cli.SetEnvironmentVariable("Telegram__ApiId", "12345");
        cli.SetEnvironmentVariable("Telegram__ApiHash", "fedcba9876543210fedcba9876543210");
        cli.SetEnvironmentVariable("Telegram__Phone", "+20000000000");

        // Act
        CliRunResult result = await cli.RunAsync("--auth", "--api-id", apiId, "--api-hash", apiHash, "--phone", phoneNumber);

        // Assert
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(new[] { apiId, apiHash, phoneNumber }, cli.ReadMockCalls().Single().Arguments.ToArray());
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCredentialsAreInEnvironmentVariablesAndAppSettings_PrefersEnvironmentVariables()
    {
        // Arrange
        const string apiId = "67890";
        const string apiHash = "fedcba9876543210fedcba9876543210";
        const string phoneNumber = "+20000000000";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpSuccessfulLogin(telegramClient, "Bob"));
        cli.SetEnvironmentVariable("Telegram__ApiId", apiId);
        cli.SetEnvironmentVariable("Telegram__ApiHash", apiHash);
        cli.SetEnvironmentVariable("Telegram__Phone", phoneNumber);
        cli.WriteAppSettings(new
        {
            Telegram = new { ApiId = "13579", ApiHash = "00112233445566778899aabbccddeeff", Phone = "+30000000000" },
        });

        // Act
        CliRunResult result = await cli.RunAsync("--auth");

        // Assert
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(new[] { apiId, apiHash, phoneNumber }, cli.ReadMockCalls().Single().Arguments.ToArray());
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCredentialsAreSplitBetweenSources_CombinesThem()
    {
        // Arrange
        const string apiId = "12345";
        const string apiHash = "fedcba9876543210fedcba9876543210";
        const string phoneNumber = "+30000000000";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpSuccessfulLogin(telegramClient, "Carol"));
        cli.SetEnvironmentVariable("Telegram__ApiHash", apiHash);
        cli.WriteAppSettings(new { Telegram = new { Phone = phoneNumber } });

        // Act
        CliRunResult result = await cli.RunAsync("--auth", "--api-id", apiId);

        // Assert
        Assert.AreEqual(0, result.ExitCode, result.StandardError);
        CollectionAssert.AreEqual(new[] { apiId, apiHash, phoneNumber }, cli.ReadMockCalls().Single().Arguments.ToArray());
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenCredentialsAreMissing_ReportsAllErrorsWithUsageWithoutLogin()
    {
        // Arrange
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpFailedLogin(telegramClient, "LOGIN_NOT_EXPECTED"));

        // Act
        CliRunResult result = await cli.RunAsync("--auth");

        // Assert
        Assert.AreEqual(2, result.ExitCode, result.StandardError);
        StringAssert.Contains(result.StandardError, "--api-id is required and must be a positive number.");
        StringAssert.Contains(result.StandardError, "--api-hash is required.");
        StringAssert.Contains(result.StandardError, "--phone is required.");
        StringAssert.Contains(result.StandardError, "Usage:");
        Assert.AreEqual(string.Empty, result.StandardOutput);
        Assert.IsEmpty(cli.ReadMockCalls());
    }

    [TestMethod]
    [DataRow("abc", "0123456789abcdef0123456789abcdef", "+10000000000", "--api-id is required and must be a positive number.")]
    [DataRow("0", "0123456789abcdef0123456789abcdef", "+10000000000", "--api-id is required and must be a positive number.")]
    [DataRow("12345", " ", "+10000000000", "--api-hash is required.")]
    [DataRow("12345", "0123456789abcdef0123456789abcdef", " ", "--phone is required.")]
    public async Task ExecuteAsync_WhenOneCredentialIsInvalid_ReportsOnlyItsErrorWithoutLogin(
        string apiId,
        string apiHash,
        string phoneNumber,
        string expectedError)
    {
        // Arrange
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpFailedLogin(telegramClient, "LOGIN_NOT_EXPECTED"));

        // Act
        CliRunResult result = await cli.RunAsync("--auth", "--api-id", apiId, "--api-hash", apiHash, "--phone", phoneNumber);

        // Assert
        Assert.AreEqual(2, result.ExitCode, result.StandardError);
        StringAssert.Contains(result.StandardError, expectedError);
        Assert.AreEqual(1, result.StandardError.Split(" is required").Length - 1, result.StandardError);
        Assert.IsEmpty(cli.ReadMockCalls());
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenApiHashHasInvalidFormat_ReturnsFailureWithoutLogin()
    {
        // Arrange
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpFailedLogin(telegramClient, "LOGIN_NOT_EXPECTED"));

        // Act
        CliRunResult result = await cli.RunAsync("--auth", "--api-id", "12345", "--api-hash", "not-a-hash", "--phone", "+10000000000");

        // Assert
        Assert.AreEqual(1, result.ExitCode, result.StandardError);
        StringAssert.Contains(result.StandardError, "Error: Telegram ApiHash must contain exactly 32 hexadecimal characters.");
        Assert.IsEmpty(cli.ReadMockCalls());
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenTelegramRejectsLogin_ReturnsFailureWithTelegramError()
    {
        // Arrange
        const string telegramError = "PHONE_NUMBER_INVALID";
        using var cli = TelegramMcpCli.Create<ITelegramAuthorizationClientWrapper>(
            telegramClient => SetUpFailedLogin(telegramClient, telegramError));

        // Act
        CliRunResult result = await cli.RunAsync(
            "--auth", "--api-id", "12345", "--api-hash", "0123456789abcdef0123456789abcdef", "--phone", "+10000000000");

        // Assert
        Assert.AreEqual(1, result.ExitCode, result.StandardError);
        StringAssert.Contains(result.StandardError, $"Error: {telegramError}");
        Assert.DoesNotContain("Authorized as", result.StandardError);
        Assert.AreEqual(string.Empty, result.StandardOutput);
        Assert.HasCount(1, cli.ReadMockCalls());
    }

    private static void SetUpSuccessfulLogin(ITelegramAuthorizationClientWrapper telegramClient, string userFirstName) =>
        telegramClient.LoginAsync(default!, default!, default!)
            .ReturnsForAnyArgs(new User { id = 1, first_name = userFirstName });

    private static void SetUpFailedLogin(ITelegramAuthorizationClientWrapper telegramClient, string telegramError) =>
        telegramClient.LoginAsync(default!, default!, default!)
            .ReturnsForAnyArgs(Task.FromException<User>(new RpcException(400, telegramError)));
}
