namespace Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

using System.Globalization;
using System.Text.Json;
using NSubstitute;

/// <summary>Passes the calls received by the mock from the CLI process to the test process through a file.</summary>
public static class MockCallLog
{
    // The types of the Telegram library keep their data in fields.
    private static readonly JsonSerializerOptions FieldSerializerOptions = new() { IncludeFields = true };

    /// <summary>Writes the calls received by the mock.</summary>
    /// <param name="mock">The mock created by NSubstitute.</param>
    /// <param name="callLogPath">The call log file path.</param>
    public static void Write(object mock, string callLogPath)
    {
        IEnumerable<MockCall> calls = mock.ReceivedCalls().Select(call => new MockCall(
            call.GetMethodInfo().Name,
            [.. call.GetArguments().Select(FormatArgument)]));
        File.WriteAllText(callLogPath, JsonSerializer.Serialize(calls));
    }

    /// <summary>Reads the calls received by the mock.</summary>
    /// <param name="callLogPath">The call log file path.</param>
    /// <returns>The calls in the order they were made.</returns>
    public static IReadOnlyList<MockCall> Read(string callLogPath) =>
        JsonSerializer.Deserialize<MockCall[]>(File.ReadAllText(callLogPath))!;

    private static string? FormatArgument(object? argument) => argument switch
    {
        null => null,
        DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
        IConvertible value => value.ToString(CultureInfo.InvariantCulture),
        _ => $"{argument.GetType().Name} {JsonSerializer.Serialize(argument, argument.GetType(), FieldSerializerOptions)}",
    };
}
