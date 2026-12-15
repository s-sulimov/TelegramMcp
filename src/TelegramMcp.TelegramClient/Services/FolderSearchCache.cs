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
    public FolderSearchCache()
    {
    }

    /// <summary>Gets a cached search snapshot.</summary>
    /// <param name="searchId">Search identifier.</param>
    /// <returns>The cached snapshot, or <see langword="null"/> when absent.</returns>
    public SearchResultSnapshot? Get(string searchId)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (!this.entries.TryGetValue(searchId, out CacheEntry? entry))
        {
            return null;
        }

        if (entry.IsExpired(now))
        {
            this.entries.TryRemove(new KeyValuePair<string, CacheEntry>(searchId, entry));
            return null;
        }

        entry.Touch(now);
        return entry.Search;
    }

    /// <summary>Stores a search snapshot with sliding expiration.</summary>
    /// <param name="cached">Search snapshot to store.</param>
    public void Store(SearchResultSnapshot cached)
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
        foreach (KeyValuePair<string, CacheEntry> entry in this.entries)
        {
            if (entry.Value.IsExpired(now))
            {
                this.entries.TryRemove(entry);
            }
        }
    }

    private sealed class CacheEntry(SearchResultSnapshot search, DateTimeOffset createdUtc)
    {
        private long lastUsedUtcTicks = createdUtc.UtcTicks;

        public SearchResultSnapshot Search { get; } = search;

        public DateTimeOffset LastUsedUtc => new(Interlocked.Read(ref this.lastUsedUtcTicks), TimeSpan.Zero);

        public bool IsExpired(DateTimeOffset now) => now - this.LastUsedUtc >= Ttl;

        public void Touch(DateTimeOffset now) => Interlocked.Exchange(
            ref this.lastUsedUtcTicks,
            now.UtcTicks);
    }
}
