namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Retains the newest unique messages up to the configured result limit.</summary>
internal sealed class SearchResultAccumulator
{
    private readonly int maxMatches;
    private readonly Lock sync = new();
    private readonly SortedSet<Entry> ordered = new(EntryComparer.Instance);
    private readonly Dictionary<(long PeerId, int MessageId), Entry> entries = [];
    private bool truncated;

    public SearchResultAccumulator(int maxMatches)
    {
        this.maxMatches = Math.Max(1, maxMatches);
    }

    public bool Truncated
    {
        get
        {
            lock (this.sync)
            {
                return this.truncated;
            }
        }
    }

    public void TryAdd(long peerId, int messageId, FoundMessage message)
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

    public FoundMessage[] GetOrdered()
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
        public static EntryComparer Instance { get; } = new();

        public int Compare(Entry? left, Entry? right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            if (left is null)
            {
                return -1;
            }

            if (right is null)
            {
                return 1;
            }

            var dateComparison = right.Message.Date.CompareTo(left.Message.Date);
            if (dateComparison != 0)
            {
                return dateComparison;
            }

            var linkComparison = StringComparer.Ordinal.Compare(left.Message.Link, right.Message.Link);
            if (linkComparison != 0)
            {
                return linkComparison;
            }

            var peerComparison = left.Key.PeerId.CompareTo(right.Key.PeerId);
            return peerComparison != 0
                ? peerComparison
                : left.Key.MessageId.CompareTo(right.Key.MessageId);
        }
    }
}
