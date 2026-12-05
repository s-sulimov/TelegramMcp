namespace Sulimov.TelegramMcp.Tools;

/// <summary>Options for MCP Telegram tools.</summary>
public sealed class ToolsOptions
{
    /// <summary>Gets or sets default page size.</summary>
    public int DefaultPageSize { get; set; } = 20;

    /// <summary>Gets or sets maximum number of matches stored for a search.</summary>
    public int MaxMatches { get; set; } = 1000;
}
