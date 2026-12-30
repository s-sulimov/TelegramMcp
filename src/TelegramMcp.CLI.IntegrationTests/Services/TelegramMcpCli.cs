namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;
using WTelegram;

/// <summary>
/// Runs the built CLI with the startup hook that replaces a CLI service with a mock.
/// The files of one test, such as the mock call log, are in its own directory, which is deleted after the test.
/// </summary>
internal sealed class TelegramMcpCli : IDisposable
{
    private const string AppSettingsFileName = "appsettings.json";
    private const string SessionFileName = "telegram.session";
    private const string DefaultLogDirectoryName = "logs";
    private const string TelegramVariablePrefix = "Telegram__";
    private const string HostEnvironmentVariable = "DOTNET_ENVIRONMENT";

    private static readonly string ExecutableName = OperatingSystem.IsWindows() ? "TelegramMcp.exe" : "TelegramMcp";
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, string> environmentVariables = [];
    private string applicationDirectory = CliApplication.SharedDirectory;
    private string? configuredLogPath;

    private TelegramMcpCli(string rootDirectory, string mockSetup)
    {
        this.RootDirectory = rootDirectory;
        this.MockSetup = mockSetup;
        this.CallLogPath = Path.Combine(rootDirectory, "mock-calls.json");
        this.configuredLogPath = Path.Combine(rootDirectory, "server-logs", "server-.log");
    }

    /// <summary>Gets the directory with the files of the test.</summary>
    internal string RootDirectory { get; }

    /// <summary>Gets the path of the file that records the calls made to the mock.</summary>
    internal string CallLogPath { get; }

    /// <summary>Gets the directory with the log files of the server.</summary>
    internal string LogDirectory => this.configuredLogPath is null
        ? Path.Combine(this.applicationDirectory, DefaultLogDirectoryName)
        : Path.GetDirectoryName(this.configuredLogPath)!;

    private string MockSetup { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!Directory.Exists(this.RootDirectory))
        {
            return;
        }

        Directory.Delete(this.RootDirectory, recursive: true);
    }

    /// <summary>Prepares the CLI and the directory with the files of the test.</summary>
    /// <typeparam name="TService">The CLI service to replace with a mock.</typeparam>
    /// <param name="setUpMock">The call of a static method that sets up the mock. The method runs in the CLI process, and its arguments are passed there as JSON.</param>
    /// <returns>The CLI ready to run.</returns>
    internal static TelegramMcpCli Create<TService>(Expression<Action<TService>> setUpMock)
        where TService : class
    {
        var rootDirectory = CliApplication.CreateRunDirectoryPath("test");
        TelegramMcpCli cli = new(rootDirectory, MockSetupHelper.FormatMethodCall(setUpMock));
        Directory.CreateDirectory(rootDirectory);
        return cli;
    }

    /// <summary>Sets an environment variable of the CLI process.</summary>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The variable value.</param>
    internal void SetEnvironmentVariable(string name, string value) => this.environmentVariables[name] = value;

    /// <summary>Replaces appsettings.json. The test gets its own CLI copy, so the other tests are not affected.</summary>
    /// <param name="settings">The object to write as JSON.</param>
    internal void WriteAppSettings(object settings)
    {
        this.EnsureOwnApplicationCopy();
        File.WriteAllText(Path.Combine(this.applicationDirectory, AppSettingsFileName), JsonSerializer.Serialize(settings));
    }

    /// <summary>Makes the server write its log to the default place. The test gets its own CLI copy for that.</summary>
    internal void UseDefaultLogPath()
    {
        this.EnsureOwnApplicationCopy();
        this.configuredLogPath = null;
    }

    /// <summary>
    /// Creates a Telegram session without a user, encrypted with the application hash. The CLI can read it only with the same hash,
    /// and cannot connect with it. The test gets its own CLI copy for that.
    /// </summary>
    /// <param name="apiHash">The Telegram application hash.</param>
    internal void CreateUnauthorizedSession(string apiHash)
    {
        this.EnsureOwnApplicationCopy();
        using Client client = new(1, apiHash, Path.Combine(this.applicationDirectory, SessionFileName));

        // WTelegramClient saves the session only after it connects, so the test calls its private method.
        var session = typeof(Client).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(client)!;
        session.GetType().GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(session, null);
    }

    /// <summary>Runs the CLI with the startup hook and waits for it to exit.</summary>
    /// <param name="arguments">The command line arguments.</param>
    /// <returns>The exit code and the captured output.</returns>
    internal async Task<CliRunResult> RunAsync(params string[] arguments)
    {
        using Process process = Process.Start(this.CreateStartInfo(arguments)) ?? throw new InvalidOperationException("The CLI process did not start.");
        process.StandardInput.Close();
        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
        Task<string> standardError = process.StandardError.ReadToEndAsync();

        using CancellationTokenSource timeout = new(ProcessTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"The CLI did not exit within {ProcessTimeout}.");
        }

        return new CliRunResult(process.ExitCode, await standardOutput, await standardError);
    }

    /// <summary>Starts the CLI in the MCP server mode. The log is written to the directory of the test.</summary>
    /// <param name="arguments">The command line arguments.</param>
    /// <returns>The session with a connected MCP client.</returns>
    internal Task<McpServerSession> StartServerAsync(params string[] arguments) =>
        McpServerSession.StartAsync(this.CreateStartInfo(
            this.configuredLogPath is null ? arguments : [$"--Logging:File:Path={this.configuredLogPath}", .. arguments]));

    /// <summary>Reads the log of the server. The server must be stopped.</summary>
    /// <returns>The log lines, or an empty list when the server logged nothing.</returns>
    internal IReadOnlyList<string> ReadLog() => Directory.Exists(this.LogDirectory)
        ? [.. Directory.EnumerateFiles(this.LogDirectory).Order().SelectMany(File.ReadLines)]
        : [];

    /// <summary>Reads the calls made to the mock. The CLI writes them when it exits.</summary>
    /// <returns>The calls in the order they were made.</returns>
    internal IReadOnlyList<MockCall> ReadMockCalls() => MockCallLog.Read(this.CallLogPath);

    private ProcessStartInfo CreateStartInfo(string[] arguments)
    {
        ProcessStartInfo startInfo = new(Path.Combine(this.applicationDirectory, ExecutableName), arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            WorkingDirectory = this.applicationDirectory,
        };
        this.ConfigureEnvironment(startInfo.Environment);
        return startInfo;
    }

    private void EnsureOwnApplicationCopy()
    {
        if (this.applicationDirectory != CliApplication.SharedDirectory)
        {
            return;
        }

        this.applicationDirectory = Path.Combine(this.RootDirectory, "app");
        CliApplication.CopyTo(this.applicationDirectory);
    }

    private void ConfigureEnvironment(IDictionary<string, string?> environment)
    {
        // The developer's own Telegram settings must not affect the tests.
        environment[HostEnvironmentVariable] = "Production";
        foreach (var name in environment.Keys.Where(name => name.StartsWith(TelegramVariablePrefix, StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            environment.Remove(name);
        }

        environment[FakeEnvironment.StartupHooksVariable] = typeof(FakeEnvironment).Assembly.Location;
        environment[FakeEnvironment.MockSetupVariable] = this.MockSetup;
        environment[FakeEnvironment.CallLogPathVariable] = this.CallLogPath;
        foreach ((var name, var value) in this.environmentVariables)
        {
            environment[name] = value;
        }
    }
}
