namespace Sulimov.TelegramMcp.CLI;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>
/// Handles the <c>--auth</c> mode: validates the input and performs the Telegram authorization.
/// </summary>
/// <param name="configuration">Configuration containing the Telegram credentials.</param>
/// <param name="authorizationService">Telegram authorization service.</param>
/// <param name="logger">Logger for authorization results.</param>
internal sealed partial class AuthCommand(
    IConfiguration configuration,
    IAuthorizationService authorizationService,
    ILogger<AuthCommand> logger)
{
    /// <summary>Command-line flag selecting authorization mode.</summary>
    internal const string Flag = "--auth";

    /// <summary>Configuration key for the Telegram application identifier.</summary>
    internal const string ApiIdKey = "Telegram:ApiId";

    /// <summary>Configuration key for the Telegram application hash.</summary>
    internal const string ApiHashKey = "Telegram:ApiHash";

    /// <summary>Configuration key for the account phone number.</summary>
    internal const string PhoneKey = "Telegram:Phone";

    /// <summary>Authorization command usage information.</summary>
    internal const string Usage = """
        Usage:
          TelegramMcp.CLI --auth --api-id <id> --api-hash <hash> --phone <+1234567890>

        Options:
          --auth             Run only the Telegram authorization and exit.
          --api-id <id>      Telegram application id (https://my.telegram.org).
          --api-hash <hash>  Telegram application hash.
          --phone <number>   Account phone number in international format.

        The values can also be provided via the environment variables
        Telegram__ApiId, Telegram__ApiHash and Telegram__Phone or via the ApiId,
        ApiHash and Phone values of the "Telegram" section in appsettings.json
        next to the executable. Command-line options take precedence over
        environment variables, which take precedence over appsettings.json.
        The verification code and the two-step verification password
        (if enabled) are requested interactively.
        """;

    /// <summary>
    /// Command line switches mapped to configuration keys. Environment variables
    /// 'Telegram__ApiId', 'Telegram__ApiHash' and 'Telegram__Phone' are supported as well.
    /// </summary>
    internal static readonly IDictionary<string, string> SwitchMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["--api-id"] = ApiIdKey,
        ["--api-hash"] = ApiHashKey,
        ["--phone"] = PhoneKey,
    };

    private const int SuccessExitCode = 0;
    private const int AuthorizationFailureExitCode = 1;
    private const int InvalidArgumentsExitCode = 2;

    /// <summary>
    /// Runs the authorization.
    /// </summary>
    /// <returns>The process exit code.</returns>
    internal async Task<int> ExecuteAsync()
    {
        var apiId = configuration[ApiIdKey];
        var apiHash = configuration[ApiHashKey];
        var phone = configuration[PhoneKey];

        if (!this.ValidateArguments(apiId, apiHash, phone))
        {
            return InvalidArgumentsExitCode;
        }

        var authorizationResult = await authorizationService.AuthorizeAsync(apiId!.Trim(), apiHash!.Trim(), phone!.Trim());
        if (authorizationResult.StartsWith("Error:", StringComparison.Ordinal))
        {
            LogAuthError(logger, authorizationResult);
            return AuthorizationFailureExitCode;
        }

        LogAuthResult(logger, authorizationResult);
        return SuccessExitCode;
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
}
