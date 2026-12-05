namespace Sulimov.TelegramMcp.TelegramClient;

using TL;

/// <summary>Extracts absolute URLs contained in a Telegram message.</summary>
internal static class MessageLinkExtractor
{
    /// <summary>Extracts and de-duplicates absolute URLs.</summary>
    /// <param name="text">Message text containing the entities.</param>
    /// <param name="entities">Telegram message entities.</param>
    /// <param name="webPageUrl">Optional URL from the message preview.</param>
    /// <returns>Distinct absolute URLs found in the message.</returns>
    public static IReadOnlyList<string> Extract(string? text, MessageEntity[]? entities, string? webPageUrl = null)
    {
        List<string> links = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(text) && entities is not null)
        {
            foreach (MessageEntity entity in entities)
            {
                AddLink(GetEntityUrl(text, entity), links, seen);
            }
        }

        if (!string.IsNullOrWhiteSpace(webPageUrl))
        {
            AddLink(webPageUrl, links, seen);
        }

        return links;
    }

    private static string? GetEntityUrl(string text, MessageEntity? entity)
    {
        return entity switch
        {
            MessageEntityUrl url => SliceUtf16(text, url.offset, url.length),
            MessageEntityTextUrl textUrl => textUrl.url,
            _ => null,
        };
    }

    private static void AddLink(string? value, List<string> links, HashSet<string> seen)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var normalized = value.Trim();
        if (!Uri.TryCreate(normalized, UriKind.Absolute, out Uri? absolute) &&
            !normalized.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "https://" + normalized.TrimStart('/');
            Uri.TryCreate(normalized, UriKind.Absolute, out absolute);
        }

        if (absolute is null || (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }

        var result = absolute.AbsoluteUri;
        if (seen.Add(result))
        {
            links.Add(result);
        }
    }

    private static string SliceUtf16(string text, int offset, int length)
    {
        if (offset < 0 || length <= 0 || offset >= text.Length)
        {
            return string.Empty;
        }

        var end = Math.Min(text.Length, offset + length);
        return text[offset..end];
    }
}
