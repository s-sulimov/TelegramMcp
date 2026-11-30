namespace Sulimov.TelegramMcp.Tools;

/// <summary>Options for MCP Telegram tools.</summary>
public sealed class ToolsOptions
{
    /// <summary>Default page size.</summary>
    public int DefaultPageSize { get; set; } = 20;

    /// <summary>Maximum number of matches stored for a search.</summary>
    public int MaxMatches { get; set; } = 1000;
}
