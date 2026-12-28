namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

/// <summary>Reads the responses of the search tool.</summary>
internal static class CallToolResultExtensions
{
    private static readonly JsonSerializerOptions ResponseSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>Checks that the response is successful and reads it.</summary>
    /// <param name="result">The response.</param>
    /// <returns>The page of found messages.</returns>
    internal static SearchPage ReadPage(this CallToolResult result) => ReadContent<SearchPage>(result, isError: false);

    /// <summary>Checks that the response is an error and reads it.</summary>
    /// <param name="result">The response.</param>
    /// <returns>The error.</returns>
    internal static SearchError ReadError(this CallToolResult result) => ReadContent<SearchError>(result, isError: true);

    private static TContent ReadContent<TContent>(CallToolResult result, bool isError)
    {
        // Clients without the support of structured content read the same JSON from the text.
        var text = ((TextContentBlock)result.Content.Single()).Text;
        Assert.AreEqual(isError, result.IsError, text);
        Assert.AreEqual(text, result.StructuredContent?.GetRawText());
        return JsonSerializer.Deserialize<TContent>(text, ResponseSerializerOptions)!;
    }
}
