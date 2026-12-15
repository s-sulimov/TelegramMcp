namespace Sulimov.TelegramMcp.TelegramClient;

using System.Collections.Concurrent;

/// <summary>Stores paged Telegram search results in memory.</summary>
internal sealed class FolderSearchCache
{
    private const int Capacity = 20;
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, CacheEntry> entries = new();
    private readonly Lock sync = new();

    /// <summary>Initializes a new instance of the <see cref="FolderSearchCache"/> class.</summary>
    internal FolderSearchCache()
    {
    }

    /// <summary>Gets a cached search snapshot.</summary>
    /// <param name="searchId">Search identifier.</param>
    /// <returns>The cached snapshot, or <see langword="null"/> when absent.</returns>
    internal SearchResultSnapshot? Get(string searchId)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (!this.entries.TryGetValue(searchId, out CacheEntry? cacheEntry))
        {
            return null;
        }

        if (cacheEntry.IsExpired(now))
        {
            this.entries.TryRemove(new KeyValuePair<string, CacheEntry>(searchId, cacheEntry));
            return null;
        }

        cacheEntry.Touch(now);
        return cacheEntry.Search;
    }

    /// <summary>Stores a search snapshot with sliding expiration.</summary>
    /// <param name="cached">Search snapshot to store.</param>
    internal void Store(SearchResultSnapshot cached)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        lock (this.sync)
        {
            this.RemoveExpired(now);
            while (this.entries.Count >= Capacity)
            {
                KeyValuePair<string, CacheEntry> oldest = this.entries
                    .MinBy(entry => entry.Value.LastUsedUtc);
                if (oldest.Key is null)
                {
                    break;
                }

                this.entries.TryRemove(oldest);
            }

            this.entries[cached.SearchId] = new CacheEntry(cached, now);
        }
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (KeyValuePair<string, CacheEntry> cacheEntry in this.entries)
        {
            if (cacheEntry.Value.IsExpired(now))
            {
                this.entries.TryRemove(cacheEntry);
            }
        }
    }

    private sealed class CacheEntry(SearchResultSnapshot search, DateTimeOffset createdUtc)
    {
        private long lastUsedUtcTicks = createdUtc.UtcTicks;

        internal SearchResultSnapshot Search { get; } = search;

        internal DateTimeOffset LastUsedUtc => new(Interlocked.Read(ref this.lastUsedUtcTicks), TimeSpan.Zero);

        internal bool IsExpired(DateTimeOffset now) => now - this.LastUsedUtc >= Ttl;

        internal void Touch(DateTimeOffset now) => Interlocked.Exchange(
            ref this.lastUsedUtcTicks,
            now.UtcTicks);
    }
}
