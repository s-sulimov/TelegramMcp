namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>Searches messages in Telegram.</summary>
public interface IMessageSearchService : IDisposable
{
    /// <summary>Starts a new search in telegram folder and returns its first page.</summary>
    /// <param name="request">Search parameters.</param>
    /// <param name="cancellationToken">Token used to cancel the search.</param>
    /// <returns>The first page or a search failure.</returns>
    Task<FolderSearchResult> SearchInFolderAsync(FolderSearchRequest request, CancellationToken cancellationToken);

    /// <summary>Returns a page from an existing search without querying Telegram.</summary>
    /// <param name="searchId">Identifier of the cached search.</param>
    /// <param name="offset">Zero-based offset into the results.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>The requested page or a search failure.</returns>
    Task<FolderSearchResult> GetPageAsync(string searchId, int offset, CancellationToken cancellationToken);
}
