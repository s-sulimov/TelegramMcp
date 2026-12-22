namespace Sulimov.TelegramMcp.TelegramClient;

using TL;

/// <summary>Collects the activity of Telegram chats.</summary>
public interface IChatStatisticsService
{
    /// <summary>Loads the Telegram folders with their chats.</summary>
    /// <returns>The folders of the authorized user.</returns>
    Task<Messages_DialogFilters> GetFoldersAsync();

    /// <summary>Collects the activity of a chat.</summary>
    /// <param name="peer">Chat to inspect.</param>
    /// <param name="from">Inclusive start of the period.</param>
    /// <param name="until">Inclusive end of the period.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>The activity of the chat.</returns>
    Task<ChatStatistics> CollectAsync(InputPeer peer, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);
}
