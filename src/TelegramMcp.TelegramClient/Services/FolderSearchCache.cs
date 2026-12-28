namespace Sulimov.TelegramMcp.TelegramClient;

using Microsoft.Extensions.Caching.Memory;

/// <summary>Stores paged Telegram search results in memory.</summary>
internal sealed class FolderSearchCache : IDisposable
{
    private const int Capacity = 20;
    private const double EvictionFraction = 0.1;
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    private readonly MemoryCache memoryCache = new(new MemoryCacheOptions { SizeLimit = Capacity });
    private readonly Lock sync = new();

    /// <inheritdoc/>
    public void Dispose() => this.memoryCache.Dispose();

    /// <summary>Gets a cached search snapshot.</summary>
    /// <param name="searchId">Search identifier.</param>
    /// <returns>The cached snapshot, or <see langword="null"/> when absent.</returns>
    internal SearchResultSnapshot? Get(string searchId) =>
        this.memoryCache.TryGetValue(searchId, out SearchResultSnapshot? snapshot) ? snapshot : null;

    /// <summary>Stores a search snapshot with sliding expiration.</summary>
    /// <param name="cached">Search snapshot to store.</param>
    internal void Store(SearchResultSnapshot cached)
    {
        MemoryCacheEntryOptions entryOptions = new()
        {
            Size = 1,
            SlidingExpiration = Ttl,
        };

        lock (this.sync)
        {
            // MemoryCache rejects new entries once the size limit is reached, so the least recently used ones are evicted first.
            if (this.memoryCache.Count >= Capacity)
            {
                this.memoryCache.Compact(EvictionFraction);
            }

            this.memoryCache.Set(cached.SearchId, cached, entryOptions);
        }
    }
}
