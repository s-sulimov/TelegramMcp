namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>An error response of the search tool, as an MCP client sees it.</summary>
/// <param name="Code">The error code.</param>
/// <param name="Message">The error message.</param>
internal sealed record SearchError(string Code, string Message);
