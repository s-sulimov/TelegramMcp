namespace Sulimov.TelegramMcp.CLI;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>
/// Handles the <c>--auth</c> mode: validates the input and performs the Telegram authorization.
/// </summary>
internal sealed partial class AuthCommand(
    IConfiguration configuration,
    IAuthorizationService authorizationService,
    ILogger<AuthCommand> logger)
{
    public const string Flag = "--auth";

    public const string ApiIdKey = "Telegram:ApiId";
    public const string ApiHashKey = "Telegram:ApiHash";
    public const string PhoneKey = "Telegram:Phone";

    private const int SuccessExitCode = 0;
    private const int AuthorizationFailureExitCode = 1;
    private const int InvalidArgumentsExitCode = 2;

    /// <summary>
    /// Command line switches mapped to configuration keys. Environment variables
    /// 'Telegram__ApiId', 'Telegram__ApiHash' and 'Telegram__Phone' are supported as well.
    /// </summary>
    public static readonly IDictionary<string, string> SwitchMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["--api-id"] = ApiIdKey,
        ["--api-hash"] = ApiHashKey,
        ["--phone"] = PhoneKey,
    };

    public const string Usage = """
        Usage:
          TelegramMcp.CLI --auth --api-id <id> --api-hash <hash> --phone <+1234567890>

        Options:
          --auth             Run only the Telegram authorization and exit.
          --api-id <id>      Telegram application id (https://my.telegram.org).
          --api-hash <hash>  Telegram application hash.
          --phone <number>   Account phone number in international format.

        The values can also be provided via the environment variables
        Telegram__ApiId, Telegram__ApiHash and Telegram__Phone.
        The verification code and the two-step verification password
        (if enabled) are requested interactively.
        """;

    /// <summary>
    /// Runs the authorization.
    /// </summary>
    /// <returns>The process exit code.</returns>
    public async Task<int> ExecuteAsync()
    {
        var apiId = configuration[ApiIdKey];
        var apiHash = configuration[ApiHashKey];
        var phone = configuration[PhoneKey];

        if (!ValidateArguments(apiId, apiHash, phone))
        {
            return InvalidArgumentsExitCode;
        }

        var result = await authorizationService.AuthorizeAsync(apiId!.Trim(), apiHash!.Trim(), phone!.Trim());
        if (result.StartsWith("Error:", StringComparison.Ordinal))
        {
            LogAuthError(logger, result);
            return AuthorizationFailureExitCode;
        }

        LogAuthResult(logger, result);
        return SuccessExitCode;
    }

    private bool ValidateArguments(string? apiId, string? apiHash, string? phone)
    {
        List<string> errors = [];
        if (!int.TryParse(apiId, out var parsedApiId) || parsedApiId <= 0)
        {
            errors.Add("--api-id is required and must be a positive number.");
        }

        if (string.IsNullOrWhiteSpace(apiHash))
        {
            errors.Add("--api-hash is required.");
        }

        if (string.IsNullOrWhiteSpace(phone))
        {
            errors.Add("--phone is required.");
        }

        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                LogAuthError(logger, error);
            }

            Console.Error.WriteLine();
            Console.Error.WriteLine(Usage);
            return false;
        }

        return true;
    }

    [LoggerMessage(
        EventName = "AuthError",
        Level = LogLevel.Error,
        Message = "{error}")]
    private static partial void LogAuthError(ILogger logger, string error);

    [LoggerMessage(
        EventName = "AuthResult",
        Level = LogLevel.Information,
        Message = "{result}")]
    private static partial void LogAuthResult(ILogger logger, string result);
}
