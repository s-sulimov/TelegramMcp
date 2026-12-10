namespace Sulimov.TelegramMcp.Tools;

using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using Sulimov.TelegramMcp.TelegramClient;

/// <summary>Creates MCP responses using <see cref="CallToolResult"/> extension methods.</summary>
internal static class CallToolResultExtensions
{
    /// <summary>Configures a tool result with a search page response.</summary>
    /// <param name="result">The result instance to configure.</param>
    /// <param name="page">Search page to serialize.</param>
    /// <returns>The configured result.</returns>
    internal static CallToolResult WithSearchPage(this CallToolResult result, FolderSearchPage page)
    {
        var nextOffset = page.Offset + page.Messages.Count;
        var nextCursor = nextOffset < page.TotalFound
            ? $"{page.SearchId}:{nextOffset}"
            : null;

        SearchMessageDto[] messages =
        [
            .. page.Messages.Select(message =>
            {
                var text = message.Text;
                var truncated = page.MaxTextLength.HasValue && text.Length > page.MaxTextLength.Value;
                if (truncated)
                {
                    text = TruncateText(text.AsSpan(), page.MaxTextLength!.Value).ToString();
                }

                return new SearchMessageDto(
                    message.Link,
                    message.ChatTitle,
                    message.Date.ToUniversalTime().ToString(
                        "yyyy-MM-dd'T'HH:mm:ss'Z'",
                        CultureInfo.InvariantCulture),
                    text,
                    truncated,
                    message.Links);
            }),
        ];

        SearchResultDto resultDto = new(
            page.TotalFound,
            new PageDto(page.Offset, page.Messages.Count, nextCursor),
            messages,
            page.Warnings,
            page.Truncated,
            page.Complete);

        var json = JsonSerializer.Serialize(resultDto);
        result.Content = [new TextContentBlock { Text = json }];
        result.StructuredContent = JsonSerializer.SerializeToElement(resultDto);
        result.IsError = false;

        return result;
    }

    /// <summary>Configures a tool result as an error response.</summary>
    /// <param name="result">The result instance to configure.</param>
    /// <param name="code">Error code.</param>
    /// <param name="message">Error message.</param>
    /// <returns>The configured result.</returns>
    internal static CallToolResult WithError(this CallToolResult result, string code, string message)
    {
        ErrorDto errorDto = new(code, message);
        var json = JsonSerializer.Serialize(errorDto);
        result.Content = [new TextContentBlock { Text = json }];
        result.StructuredContent = JsonSerializer.SerializeToElement(errorDto);
        result.IsError = true;

        return result;
    }

    private static ReadOnlySpan<char> TruncateText(ReadOnlySpan<char> text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        var index = length;
        while (index >= 0 && !char.IsWhiteSpace(text[index]))
        {
            index--;
        }

        if (index >= 0)
        {
            return text[..index].TrimEnd();
        }

        if (length > 0 && char.IsHighSurrogate(text[length - 1]) && char.IsLowSurrogate(text[length]))
        {
            length--;
        }

        return text[..length];
    }
}
