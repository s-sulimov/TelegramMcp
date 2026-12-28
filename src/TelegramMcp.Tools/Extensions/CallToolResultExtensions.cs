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
                var messageText = message.Text;
                var truncated = page.MaxTextLength.HasValue && messageText.Length > page.MaxTextLength.Value;
                if (truncated)
                {
                    messageText = TruncateText(messageText.AsSpan(), page.MaxTextLength!.Value).ToString();
                }

                return new SearchMessageDto(
                    message.Link,
                    message.ChatTitle,
                    message.Date.ToUniversalTime().ToString(
                        "yyyy-MM-dd'T'HH:mm:ss'Z'",
                        CultureInfo.InvariantCulture),
                    messageText,
                    truncated,
                    message.Links);
            }),
        ];

        SearchResultDto resultDto = new(
            page.TotalFound,
            new PageDto(page.Offset, page.Messages.Count, nextCursor),
            messages,
            page.Warnings,
            page.SkippedChats,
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

    private static ReadOnlySpan<char> TruncateText(ReadOnlySpan<char> messageText, int maxLength)
    {
        // Whitespace at the start is not a boundary between words: a cut there would leave no text.
        messageText = messageText.TrimStart();
        if (messageText.Length <= maxLength)
        {
            return messageText;
        }

        var index = maxLength;
        while (index >= 0 && !char.IsWhiteSpace(messageText[index]))
        {
            index--;
        }

        if (index >= 0)
        {
            return messageText[..index].TrimEnd();
        }

        if (maxLength > 0 &&
            char.IsHighSurrogate(messageText[maxLength - 1]) &&
            char.IsLowSurrogate(messageText[maxLength]))
        {
            maxLength--;
        }

        return messageText[..maxLength];
    }
}
