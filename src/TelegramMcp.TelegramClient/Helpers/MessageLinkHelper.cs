namespace Sulimov.TelegramMcp.TelegramClient;

using TL;

/// <summary>Builds Telegram message links and extracts links from messages.</summary>
internal static class MessageLinkHelper
{
    /// <summary>Builds a public message link from chat and message metadata.</summary>
    /// <param name="username">Public username, if available.</param>
    /// <param name="channelId">Channel identifier used when no username is available.</param>
    /// <param name="messageId">Message identifier.</param>
    /// <param name="topicId">Optional topic identifier.</param>
    /// <returns>The message link, or <see langword="null"/> if it cannot be built.</returns>
    internal static string? BuildMessageLink(string? username, long channelId, int messageId, int? topicId = null)
    {
        if (messageId <= 0)
        {
            return null;
        }

        string? baseLink = null;
        if (!string.IsNullOrWhiteSpace(username))
        {
            var normalizedUsername = username.Trim().TrimStart('@');
            baseLink = $"https://t.me/{normalizedUsername}";
        }
        else if (channelId != 0)
        {
            baseLink = $"https://t.me/c/{channelId}";
        }

        return baseLink is null ? null : AppendMessagePath(baseLink, messageId, topicId);
    }

    /// <summary>Extracts and de-duplicates absolute URLs.</summary>
    /// <param name="messageText">Message text containing the entities.</param>
    /// <param name="entities">Telegram message entities.</param>
    /// <param name="webPageUrl">Optional URL from the message preview.</param>
    /// <returns>Distinct absolute URLs found in the message.</returns>
    internal static IReadOnlyList<string> ExtractUrls(string? messageText, MessageEntity[]? entities, string? webPageUrl = null)
    {
        List<string> links = [];
        HashSet<string> seen = new(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(webPageUrl))
        {
            AddLink(webPageUrl, links, seen);
        }

        if (string.IsNullOrEmpty(messageText))
        {
            return links;
        }

        foreach (MessageEntity entity in entities ?? [])
        {
            AddLink(GetEntityUrl(messageText, entity), links, seen);
        }

        return links;
    }

    /// <summary>Gets the URL from a message's web-page preview.</summary>
    /// <param name="media">Message media.</param>
    /// <returns>The preview URL, or <see langword="null"/> when unavailable.</returns>
    internal static string? GetWebPageUrl(MessageMedia? media) =>
        media is MessageMediaWebPage { webpage: WebPage page } ? page.url : null;

    private static string AppendMessagePath(string baseLink, int messageId, int? topicId)
    {
        return topicId.HasValue && topicId.Value > 0
            ? $"{baseLink}/{topicId}/{messageId}"
            : $"{baseLink}/{messageId}";
    }

    private static string? GetEntityUrl(string messageText, MessageEntity? entity)
    {
        return entity switch
        {
            MessageEntityUrl url => GetUrlFromText(messageText, url.offset, url.length),
            MessageEntityTextUrl textUrl => textUrl.url,
            _ => null,
        };
    }

    private static void AddLink(string? url, List<string> links, HashSet<string> seen)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        var normalizedUrl = url.Trim();

        // In "example.com:8080" the parser takes the host for a scheme. Real schemes of links have no dots.
        if (!Uri.TryCreate(normalizedUrl, UriKind.Absolute, out Uri? absolute) || absolute.Scheme.Contains('.', StringComparison.Ordinal))
        {
            normalizedUrl = "https://" + normalizedUrl.TrimStart('/');
            Uri.TryCreate(normalizedUrl, UriKind.Absolute, out absolute);
        }

        if (absolute is null || (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }

        if (seen.Add(absolute.AbsoluteUri))
        {
            links.Add(absolute.AbsoluteUri);
        }
    }

    private static string GetUrlFromText(string messageText, int urlOffset, int urlLength)
    {
        if (urlOffset < 0 || urlLength <= 0 || urlOffset >= messageText.Length)
        {
            return string.Empty;
        }

        var urlEnd = Math.Min(messageText.Length, urlOffset + urlLength);
        return messageText[urlOffset..urlEnd];
    }
}
