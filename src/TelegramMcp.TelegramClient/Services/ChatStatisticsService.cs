namespace Sulimov.TelegramMcp.TelegramClient;

using TL;
using WTelegram;

/// <summary>Collects the activity of Telegram chats for the statistics tool.</summary>
public sealed class ChatStatisticsService : IChatStatisticsService, IDisposable
{
    private readonly Client client;

    /// <summary>Initializes a new instance of the <see cref="ChatStatisticsService"/> class.</summary>
    /// <param name="options">Telegram client settings.</param>
    public ChatStatisticsService(TelegramClientOptions options)
    {
        this.client = new Client(key => key switch
        {
            "api_id" => options.ApiId,
            "api_hash" => options.ApiHash,
            _ => null,
        });
    }

    /// <summary>Calculates the average text length.</summary>
    /// <param name="totalLength">Total length of all messages.</param>
    /// <param name="messageCount">Number of messages.</param>
    /// <returns>The average length.</returns>
    public static double CalculateAverageLength(int totalLength, int messageCount) => totalLength / messageCount;

    /// <inheritdoc/>
    public Task<Messages_DialogFilters> GetFoldersAsync()
    {
        _ = this.client.LoginUserIfNeeded().Result;
        return this.client.Messages_GetDialogFilters();
    }

    /// <inheritdoc/>
    public async Task<ChatStatistics> CollectAsync(
        InputPeer peer,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        Messages_MessagesBase data = await this.client.Messages_GetHistory(peer, offset_date: until.UtcDateTime, limit: 100);
        var count = 0;
        var length = 0;
        var views = 0;
        foreach (MessageBase item in data.Messages)
        {
            if (item is Message message)
            {
                if (message.date > from.UtcDateTime)
                {
                    if (!string.IsNullOrEmpty(message.message))
                    {
                        Messages_MessageViews tmp = await this.client.Messages_GetMessagesViews(peer, [message.id], false);
                        foreach (MessageViews view in tmp.views)
                        {
                            if (view.flags.HasFlag(MessageViews.Flags.has_views))
                            {
                                views += view.views;
                            }
                        }

                        count++;
                        length += message.message.Length;
                        Thread.Sleep(200);
                    }
                }
            }
        }

        await this.client.ReadHistory(peer);
        return new ChatStatistics(peer, count, CalculateAverageLength(length, count), views, ActivityLevel(count));
    }

    /// <inheritdoc/>
    public void Dispose() => this.client.Dispose();

    private static string ActivityLevel(int count) =>
        count > 50 ? "high" : count > 10 ? "medium" : count > 0 ? "low" : "none";
}
