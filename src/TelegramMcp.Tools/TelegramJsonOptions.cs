namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>JSON serialization settings for MCP tool responses.</summary>
internal static class TelegramJsonOptions
{
    /// <summary>Default response serialization settings.</summary>
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
