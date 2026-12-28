namespace Sulimov.TelegramMcp.CLI.IntegrationTests.Fakes;

/// <summary>A call that the CLI made to the mock.</summary>
/// <param name="MethodName">The called method.</param>
/// <param name="Arguments">The argument values converted to text.</param>
public sealed record MockCall(string MethodName, IReadOnlyList<string?> Arguments);
