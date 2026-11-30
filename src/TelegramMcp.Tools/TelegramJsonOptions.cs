
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sulimov.TelegramMcp.Tools;
internal static class TelegramJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
