namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Searches messages in Telegram folders.</summary>
public interface IFolderMessageSearchService
{
    /// <summary>Starts a new search and returns its first page.</summary>
    Task<FolderSearchResult> SearchAsync(FolderSearchRequest request, CancellationToken cancellationToken);

    /// <summary>Returns a page from an existing search without querying Telegram.</summary>
    Task<FolderSearchResult> GetPageAsync(string searchId, int offset, int pageSize, CancellationToken cancellationToken);
}
