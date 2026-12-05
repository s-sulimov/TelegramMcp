namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Builds public links to Telegram channel and supergroup messages.</summary>
internal static class MessageLinkBuilder
{
    /// <summary>Builds a public message link from chat and message metadata.</summary>
    /// <param name="username">Public username, if available.</param>
    /// <param name="channelId">Channel identifier used when no username is available.</param>
    /// <param name="messageId">Message identifier.</param>
    /// <param name="topicId">Optional topic identifier.</param>
    /// <returns>The message link, or <see langword="null"/> if it cannot be built.</returns>
    public static string? Build(string? username, long channelId, int messageId, int? topicId = null)
    {
        if (messageId <= 0)
        {
            return null;
        }

        var baseLink = !string.IsNullOrWhiteSpace(username)
            ? $"https://t.me/{username.Trim().TrimStart('@')}"
            : channelId != 0 ? $"https://t.me/c/{channelId}" : null;

        return baseLink is null ? null : topicId.HasValue && topicId.Value > 0 ? $"{baseLink}/{topicId}/{messageId}" : $"{baseLink}/{messageId}";
    }
}
