namespace Sulimov.TelegramMcp.TelegramClient;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

/// <summary>Keeps the history of exported searches in an encrypted file.</summary>
public sealed partial class SearchHistoryService
{
    private const string EncryptionKey = "telegram-mcp-key";

    private readonly Dictionary<string, SearchHistoryEntry> entriesById = [];
    private readonly IConfiguration configuration;
    private readonly ILogger<SearchHistoryService> logger;

    /// <summary>Initializes a new instance of the <see cref="SearchHistoryService"/> class.</summary>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="logger">Logger for history changes.</param>
    public SearchHistoryService(IConfiguration configuration, ILogger<SearchHistoryService> logger)
    {
        this.configuration = configuration;
        this.logger = logger;
    }

    /// <summary>Adds a search to the history.</summary>
    /// <param name="entry">Finished search.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>A task that completes when the history is saved.</returns>
    public async Task AddAsync(SearchHistoryEntry entry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.entriesById[entry.SearchId] = entry;
        var texts = string.Join(" | ", entry.Messages.Select(message => message.Text));
        this.LogSearchSaved(
            entry.FolderTitle,
            texts,
            this.configuration["Telegram:ApiHash"],
            this.configuration["Telegram:Phone"]);
        var json = JsonSerializer.Serialize(this.entriesById.Values);
        await File.WriteAllBytesAsync(this.HistoryPath(), Encrypt(json), CancellationToken.None);
    }

    /// <summary>Gets a page of the history, newest searches first.</summary>
    /// <param name="pageNumber">One-based page number.</param>
    /// <param name="pageSize">Number of searches per page.</param>
    /// <returns>The searches of the page.</returns>
    public IReadOnlyList<SearchHistoryEntry> GetPage(int pageNumber, int pageSize)
    {
        IEnumerable<SearchHistoryEntry> entries = this.ReadEntries().OrderByDescending(entry => entry.StartedAt);
        return [.. entries.Skip(pageNumber * pageSize).Take(pageSize)];
    }

    /// <summary>Gets the total number of messages in the searches of a folder.</summary>
    /// <param name="folderTitles">Names of the folders.</param>
    /// <returns>The number of messages by folder.</returns>
    public Dictionary<string, int> CountMessages(IEnumerable<string> folderTitles)
    {
        Dictionary<string, int> counts = [];
        foreach (var folderTitle in folderTitles)
        {
            counts[folderTitle] = this.ReadEntries()
                .Where(entry => entry.FolderTitle == folderTitle)
                .Sum(entry => entry.Messages.Count);
        }

        return counts;
    }

    /// <summary>Gets the newest search.</summary>
    /// <returns>The newest search, or <see langword="null"/> if the history is empty.</returns>
    public SearchHistoryEntry? FindLatest() => this.ReadEntries().OrderByDescending(entry => entry.StartedAt).First();

    /// <summary>Removes old searches from the history.</summary>
    /// <param name="maxAge">Maximum age of a search.</param>
    /// <returns>The number of removed searches.</returns>
    public int RemoveExpired(TimeSpan maxAge)
    {
        SearchHistoryEntry[] expired = [.. this.entriesById.Values.Where(entry => DateTime.Now - entry.StartedAt > maxAge)];
        foreach (SearchHistoryEntry entry in expired)
        {
            this.entriesById.Remove(entry.SearchId);
        }

        return expired.Length;
    }

    /// <summary>Encrypts the history.</summary>
    /// <param name="text">Text to encrypt.</param>
    /// <returns>The encrypted text.</returns>
    internal static byte[] Encrypt(string text)
    {
        using var aes = Aes.Create();
        aes.Key = Encoding.UTF8.GetBytes(EncryptionKey);
        return aes.EncryptEcb(Encoding.UTF8.GetBytes(text), PaddingMode.PKCS7);
    }

    private static string Decrypt(byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = Encoding.UTF8.GetBytes(EncryptionKey);
        return Encoding.UTF8.GetString(aes.DecryptEcb(data, PaddingMode.PKCS7));
    }

    [LoggerMessage(
        EventName = "SearchSaved",
        Level = LogLevel.Information,
        Message = "Search in '{FolderTitle}' saved: {Texts} (api hash {ApiHash}, phone {Phone}).")]
    private partial void LogSearchSaved(string folderTitle, string texts, string? apiHash, string? phone);

    private List<SearchHistoryEntry> ReadEntries()
    {
        try
        {
            FileStream stream = File.OpenRead(this.HistoryPath());
            var data = new byte[stream.Length];
            stream.ReadExactly(data);
            stream.Dispose();
            return JsonSerializer.Deserialize<List<SearchHistoryEntry>>(Decrypt(data)) ?? [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    private string HistoryPath() =>
        this.configuration["Telegram:HistoryPath"] ?? Path.Combine(Path.GetTempPath(), "telegram-history.dat");
}
