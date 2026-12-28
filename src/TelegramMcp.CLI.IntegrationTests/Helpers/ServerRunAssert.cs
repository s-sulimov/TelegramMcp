namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>Checks what the stopped server left in stdout, stderr and the log.</summary>
internal static partial class ServerRunAssert
{
    private static readonly string[] ToolCallEventNames = ["ToolCallCompleted", "TelegramSearchCanceled"];

    /// <summary>
    /// Checks that the server exited successfully, wrote only MCP messages to stdout and nothing to stderr,
    /// and that the log has exactly the expected records about tool calls, warnings and errors.
    /// </summary>
    /// <param name="run">The result of the server run.</param>
    /// <param name="log">The log lines.</param>
    /// <param name="expectedRecords">The expected records without the time. The other informational records are not compared.</param>
    internal static void IsCleanWithLog(CliRunResult run, IReadOnlyList<string> log, params string[] expectedRecords)
    {
        IsClean(run);
        CollectionAssert.AreEqual(expectedRecords, GetSignificantRecords(log), string.Join(Environment.NewLine, log));
    }

    /// <summary>Checks that the server exited successfully, wrote only MCP messages to stdout and nothing to stderr.</summary>
    /// <param name="run">The result of the server run.</param>
    internal static void IsClean(CliRunResult run)
    {
        Assert.AreEqual(0, run.ExitCode, run.StandardError);
        Assert.AreEqual(string.Empty, run.StandardError);
        foreach (var line in run.StandardOutput.Split(Environment.NewLine))
        {
            using var message = JsonDocument.Parse(line);
            Assert.AreEqual("2.0", message.RootElement.GetProperty("jsonrpc").GetString(), line);
        }
    }

    private static string[] GetSignificantRecords(IEnumerable<string> log) =>
    [
        .. log
            .Select(line => LogRecordRegex().Match(line))
            .Where(match => match.Success)
            .Where(match => match.Groups["level"].Value is "WRN" or "ERR" or "FTL" || ToolCallEventNames.Contains(match.Groups["event"].Value))
            .Select(match => match.Groups["record"].Value),
    ];

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} [+-]\d{2}:\d{2} (?<record>\[(?<level>\w{3})\] (?<event>\S*) .*)$", RegexOptions.ExplicitCapture)]
    private static partial Regex LogRecordRegex();
}
