namespace Sulimov.TelegramMcp.TelegramClient;

/// <summary>A search page or an expected search failure.</summary>
public sealed class FolderSearchResult
{
    private FolderSearchResult(
        FolderSearchStatus status,
        FolderSearchPage? page = null,
        string? details = null,
        IReadOnlyList<string>? availableFolders = null)
    {
        this.Status = status;
        this.Page = page;
        this.Details = details;
        this.AvailableFolders = availableFolders ?? [];
    }

    /// <summary>Gets the outcome of the request.</summary>
    public FolderSearchStatus Status { get; }

    /// <summary>Gets the page, when the request succeeded.</summary>
    public FolderSearchPage? Page { get; }

    /// <summary>Gets a safe description of an invalid configuration.</summary>
    public string? Details { get; }

    /// <summary>Gets available folder names when the requested folder was not found.</summary>
    public IReadOnlyList<string> AvailableFolders { get; }

    /// <summary>Creates a successful result.</summary>
    /// <param name="page">The resulting page.</param>
    /// <returns>A successful result.</returns>
    public static FolderSearchResult CreateSuccess(FolderSearchPage page) => new(FolderSearchStatus.Success, page);

    /// <summary>Creates an unauthorized result.</summary>
    /// <returns>An unauthorized result.</returns>
    public static FolderSearchResult CreateNotAuthorized() => new(FolderSearchStatus.NotAuthorized);

    /// <summary>Creates a result for a session file that cannot be opened.</summary>
    /// <returns>A session-unavailable result.</returns>
    public static FolderSearchResult CreateSessionUnavailable() => new(FolderSearchStatus.SessionUnavailable);

    /// <summary>Creates a folder-not-found result.</summary>
    /// <param name="availableFolders">The available folder names.</param>
    /// <returns>A folder-not-found result.</returns>
    public static FolderSearchResult CreateFolderNotFound(IReadOnlyList<string> availableFolders) =>
        new(FolderSearchStatus.FolderNotFound, availableFolders: availableFolders);

    /// <summary>Creates an expired-cursor result.</summary>
    /// <returns>An expired-cursor result.</returns>
    public static FolderSearchResult CreateCursorExpired() => new(FolderSearchStatus.CursorExpired);

    /// <summary>Creates a result for a page that starts after the last found message.</summary>
    /// <returns>A cursor-out-of-range result.</returns>
    public static FolderSearchResult CreateCursorOutOfRange() => new(FolderSearchStatus.CursorOutOfRange);

    /// <summary>Creates an invalid-configuration result with a safe description.</summary>
    /// <param name="details">A safe description of the configuration error.</param>
    /// <returns>An invalid-configuration result.</returns>
    public static FolderSearchResult CreateInvalidConfiguration(string details) =>
        new(FolderSearchStatus.InvalidConfiguration, details: details);

    /// <summary>Creates a Telegram failure result.</summary>
    /// <returns>A Telegram failure result.</returns>
    public static FolderSearchResult CreateTelegramError() => new(FolderSearchStatus.TelegramError);
}
