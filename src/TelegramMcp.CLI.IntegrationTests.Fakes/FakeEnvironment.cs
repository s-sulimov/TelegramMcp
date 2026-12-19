namespace Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

/// <summary>Environment variables shared by the integration tests and the startup hook loaded into the CLI process.</summary>
public static class FakeEnvironment
{
    /// <summary>The .NET runtime variable that lists startup hook assemblies.</summary>
    public const string StartupHooksVariable = "DOTNET_STARTUP_HOOKS";

    /// <summary>The variable with the call of the test method that sets up the mock.</summary>
    public const string MockSetupVariable = "TELEGRAMMCP_MOCK_SETUP";

    /// <summary>The variable with the path of the file that records the calls made to the mock.</summary>
    public const string CallLogPathVariable = "TELEGRAMMCP_MOCK_CALL_LOG";

    /// <summary>Gets the value of a variable that the integration tests must set.</summary>
    /// <param name="variableName">The variable name.</param>
    /// <returns>The variable value.</returns>
    /// <exception cref="InvalidOperationException">The variable is not set.</exception>
    public static string GetRequiredValue(string variableName) =>
        Environment.GetEnvironmentVariable(variableName)
            ?? throw new InvalidOperationException($"The {variableName} environment variable is not set.");
}
