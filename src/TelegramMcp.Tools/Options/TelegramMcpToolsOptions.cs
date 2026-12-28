namespace Sulimov.TelegramMcp.Tools;

/// <summary>Configuration for Telegram MCP tools and their Telegram client.</summary>
public sealed class TelegramMcpToolsOptions
{
    /// <summary>Gets or sets the Telegram application identifier.</summary>
    public string ApiId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Telegram application hash.</summary>
    public string ApiHash { get; set; } = string.Empty;

    /// <summary>Gets or sets the maximum number of parallel Telegram searches.</summary>
    public int MaxParallelSearches { get; set; } = ToolsConstants.DefaultMaxParallelSearches;

    /// <summary>Gets or sets the default MCP search page size.</summary>
    public int DefaultPageSize { get; set; } = ToolsConstants.DefaultPageSize;

    /// <summary>Gets or sets the maximum number of matches retained for a search.</summary>
    public int MaxMatches { get; set; } = ToolsConstants.DefaultMaxMatches;
}
