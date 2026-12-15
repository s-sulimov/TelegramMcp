namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Retains the newest unique messages up to the configured result limit.</summary>
internal sealed class SearchResultBuilder
{
    private readonly int maxMatches;
    private readonly Lock sync = new();
    private readonly SortedSet<Entry> ordered = new(EntryComparer.Instance);
    private readonly Dictionary<(long PeerId, int MessageId), Entry> entries = [];
    private bool truncated;

    /// <summary>Initializes a new instance of the <see cref="SearchResultBuilder"/> class.</summary>
    /// <param name="maxMatches">Maximum number of retained matches.</param>
    internal SearchResultBuilder(int maxMatches)
    {
        this.maxMatches = Math.Max(1, maxMatches);
    }

    /// <summary>Gets a value indicating whether the result limit was reached.</summary>
    internal bool Truncated
    {
        get
        {
            lock (this.sync)
            {
                return this.truncated;
            }
        }
    }

    /// <summary>Adds a unique message if it belongs among the newest matches.</summary>
    /// <param name="peerId">Identifier of the message's peer.</param>
    /// <param name="messageId">Identifier of the message.</param>
    /// <param name="message">The matching message.</param>
    internal void TryAdd(long peerId, int messageId, FoundMessage message)
    {
        lock (this.sync)
        {
            (long PeerId, int MessageId) key = (peerId, messageId);
            if (this.entries.ContainsKey(key))
            {
                return;
            }

            Entry candidate = new(key, message);
            if (this.entries.Count < this.maxMatches)
            {
                this.Add(candidate);
                return;
            }

            this.truncated = true;
            Entry worst = this.ordered.Max!;
            if (EntryComparer.Instance.Compare(candidate, worst) < 0)
            {
                this.Remove(worst);
                this.Add(candidate);
            }
        }
    }

    /// <summary>Returns the retained messages in search order.</summary>
    /// <returns>The ordered messages.</returns>
    internal FoundMessage[] GetOrdered()
    {
        lock (this.sync)
        {
            return [.. this.ordered.Select(entry => entry.Message)];
        }
    }

    private void Add(Entry entry)
    {
        this.entries.Add(entry.Key, entry);
        this.ordered.Add(entry);
    }

    private void Remove(Entry entry)
    {
        this.entries.Remove(entry.Key);
        this.ordered.Remove(entry);
    }

    private sealed record Entry((long PeerId, int MessageId) Key, FoundMessage Message);

    private sealed class EntryComparer : IComparer<Entry>
    {
        internal static IComparer<Entry> Instance { get; } = new EntryComparer();

        int IComparer<Entry>.Compare(Entry? x, Entry? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return -1;
            }

            if (y is null)
            {
                return 1;
            }

            var dateComparison = y.Message.Date.CompareTo(x.Message.Date);
            if (dateComparison != 0)
            {
                return dateComparison;
            }

            var linkComparison = StringComparer.Ordinal.Compare(x.Message.Link, y.Message.Link);
            if (linkComparison != 0)
            {
                return linkComparison;
            }

            var peerComparison = x.Key.PeerId.CompareTo(y.Key.PeerId);
            return peerComparison != 0
                ? peerComparison
                : x.Key.MessageId.CompareTo(y.Key.MessageId);
        }
    }
}
