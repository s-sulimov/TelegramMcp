namespace Sulimov.TelegramMcp.Tools;

using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

/// <summary>
/// Reports arguments of a wrong JSON type to the client. The MCP library converts the arguments before it calls the tool,
/// and its own error does not say which argument is wrong.
/// </summary>
public static class ToolArgumentTypeFilter
{
    private static readonly string[] TextArguments = ["folder", "matchMode", "from", "to", "cursor"];
    private static readonly string[] TextListArguments = ["keywords"];
    private static readonly string[] IntegerArguments = ["pageSize", "maxTextLength"];

    /// <summary>Wraps a tool call handler with the check of the argument types.</summary>
    /// <param name="next">The next handler.</param>
    /// <returns>The handler that calls the next one only if the argument types are correct.</returns>
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Apply(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        (request, cancellationToken) =>
        {
            List<string> errors = FindErrors(request.Params);
            return errors.Count == 0
                ? next(request, cancellationToken)
                : ValueTask.FromResult(new CallToolResult().WithError("InvalidArguments", string.Join("; ", errors)));
        };

    /// <summary>Finds the arguments of the search tool that have a wrong JSON type.</summary>
    /// <param name="call">The tool call.</param>
    /// <returns>The error messages, or an empty list when the types are correct.</returns>
    internal static List<string> FindErrors(CallToolRequestParams? call)
    {
        if (call?.Name != TelegramTools.SearchToolName || call.Arguments is null)
        {
            return [];
        }

        List<string> errors = [];
        foreach ((var name, JsonElement value) in call.Arguments)
        {
            if (value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (TextArguments.Contains(name) && value.ValueKind != JsonValueKind.String)
            {
                errors.Add($"{name} must be a string.");
            }

            if (TextListArguments.Contains(name) && !IsTextList(value))
            {
                errors.Add($"{name} must be an array of strings.");
            }

            if (IntegerArguments.Contains(name) && !IsInteger(value))
            {
                errors.Add($"{name} must be an integer.");
            }
        }

        return errors;
    }

    private static bool IsTextList(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array &&
        value.EnumerateArray().All(item => item.ValueKind is JsonValueKind.String or JsonValueKind.Null);

    // The MCP library also accepts an integer passed as a string.
    private static bool IsInteger(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.TryGetInt32(out _),
        JsonValueKind.String => int.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
        _ => false,
    };
}
