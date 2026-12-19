namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>The result of a CLI run.</summary>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="StandardOutput">The text written to stdout.</param>
/// <param name="StandardError">The text written to stderr.</param>
internal sealed record CliRunResult(int ExitCode, string StandardOutput, string StandardError);
