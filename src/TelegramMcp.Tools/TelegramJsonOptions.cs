namespace Sulimov.TelegramMcp.Tools;

using System.Text.Json;
using System.Text.Json.Serialization;

internal static class TelegramJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
