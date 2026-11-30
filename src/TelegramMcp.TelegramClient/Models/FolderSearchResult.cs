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

    /// <summary>The outcome of the request.</summary>
    public FolderSearchStatus Status { get; }
    /// <summary>The page, when the request succeeded.</summary>
    public FolderSearchPage? Page { get; }
    /// <summary>A safe description of an invalid configuration.</summary>
    public string? Details { get; }
    /// <summary>Available folder names when the requested folder was not found.</summary>
    public IReadOnlyList<string> AvailableFolders { get; }

    /// <summary>Creates a successful result.</summary>
    public static FolderSearchResult Success(FolderSearchPage page) => new(FolderSearchStatus.Success, page);
    /// <summary>Creates an unauthorized result.</summary>
    public static FolderSearchResult NotAuthorized() => new(FolderSearchStatus.NotAuthorized);
    /// <summary>Creates a folder-not-found result.</summary>
    public static FolderSearchResult FolderNotFound(IReadOnlyList<string> availableFolders) =>
        new(FolderSearchStatus.FolderNotFound, availableFolders: availableFolders);
    /// <summary>Creates an expired-cursor result.</summary>
    public static FolderSearchResult CursorExpired() => new(FolderSearchStatus.CursorExpired);
    /// <summary>Creates an invalid-configuration result with a safe description.</summary>
    public static FolderSearchResult InvalidConfiguration(string details) =>
        new(FolderSearchStatus.InvalidConfiguration, details: details);
    /// <summary>Creates a Telegram failure result.</summary>
    public static FolderSearchResult TelegramError() => new(FolderSearchStatus.TelegramError);
}
