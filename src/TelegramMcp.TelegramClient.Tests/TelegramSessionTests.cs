namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using WTelegram;

[TestClass]
public sealed class TelegramSessionTests
{
    [TestMethod]
    public async Task MissingSessionFailsWithoutCreatingFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        using MessageSearchService service = new(new TelegramClientOptions(), NullLogger<MessageSearchService>.Instance, path);
        FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

        FolderSearchResult result = await service.SearchInFolderAsync(request, CancellationToken.None);

        Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public void DisposeDoesNotCreateClient()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using FileStream session = new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            MessageSearchService service = new(
                new TelegramClientOptions
                {
                    ApiId = "123",
                    ApiHash = "00000000000000000000000000000000",
                },
                NullLogger<MessageSearchService>.Instance,
                path);

            service.Dispose();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task SessionWithoutAuthorizedUserFailsBeforeConnecting()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        TelegramClientOptions options = new()
        {
            ApiId = "123",
            ApiHash = "00000000000000000000000000000000",
        };
        try
        {
            using (Client client = new(what => what switch
            {
                TelegramConstants.ApiIdKey => "123",
                TelegramConstants.ApiHashKey => options.ApiHash,
                TelegramConstants.SessionPathNameKey => path,
                _ => null,
            }))
            {
                Assert.AreEqual(0L, client.UserId);
            }

            Assert.IsTrue(File.Exists(path));
            using MessageSearchService service = new(options, NullLogger<MessageSearchService>.Instance, path);
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);
            FolderSearchResult result = await service.SearchInFolderAsync(request, CancellationToken.None);
            Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);

            FolderSearchResult retry = await service.SearchInFolderAsync(request, CancellationToken.None);
            Assert.AreEqual(FolderSearchStatus.NotAuthorized, retry.Status);
            using FileStream session = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task SessionAcceptsApiHashWithSurroundingWhitespace()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        const string apiHash = "00000000000000000000000000000000";
        try
        {
            using (Client client = new(what => what switch
            {
                TelegramConstants.ApiIdKey => "123",
                TelegramConstants.ApiHashKey => apiHash,
                TelegramConstants.SessionPathNameKey => path,
                _ => null,
            }))
            {
                Assert.AreEqual(0L, client.UserId);
            }

            using MessageSearchService service = new(
                new TelegramClientOptions
                {
                    ApiId = "123",
                    ApiHash = $" \t{apiHash}\r\n",
                },
                NullLogger<MessageSearchService>.Instance,
                path);
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            FolderSearchResult result = await service.SearchInFolderAsync(request, CancellationToken.None);

            Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    [DataRow("0000000000000000 0000000000000000")]
    public async Task InvalidApiHashDoesNotLockSessionOnRetry(string apiHash)
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using (File.Create(path))
            {
            }

            using MessageSearchService service = new(
                new TelegramClientOptions
                {
                    ApiId = "123",
                    ApiHash = apiHash,
                },
                NullLogger<MessageSearchService>.Instance,
                path);
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            FolderSearchResult first = await service.SearchInFolderAsync(request, CancellationToken.None);
            FolderSearchResult second = await service.SearchInFolderAsync(request, CancellationToken.None);
            Assert.AreEqual(FolderSearchStatus.InvalidConfiguration, first.Status);
            Assert.AreEqual(FolderSearchStatus.InvalidConfiguration, second.Status);
            using FileStream session = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    public async Task InvalidApiIdReturnsConfigurationError(string apiId)
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using (File.Create(path))
            {
            }

            using MessageSearchService service = new(
                new TelegramClientOptions
                {
                    ApiId = apiId,
                    ApiHash = "00000000000000000000000000000000",
                },
                NullLogger<MessageSearchService>.Instance,
                path);
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            FolderSearchResult result = await service.SearchInFolderAsync(request, CancellationToken.None);

            Assert.AreEqual(FolderSearchStatus.InvalidConfiguration, result.Status);
            StringAssert.Contains(result.Details!, "ApiId");
            using FileStream session = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task AuthorizationRejectsInvalidApiHashBeforeOpeningSession()
    {
        AuthorizationService service = new();

        var result = await service.AuthorizeAsync("123", "abc", "+123");

        StringAssert.Contains(result, "ApiHash must contain exactly 32 hexadecimal characters.");
    }

    [TestMethod]
    public async Task LockedSessionReportsItIsInUse()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Windows sharing violations are required for this test.");
        }

        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using FileStream session = new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            using MessageSearchService service = new(
                new TelegramClientOptions
                {
                    ApiId = "123",
                    ApiHash = "00000000000000000000000000000000",
                },
                NullLogger<MessageSearchService>.Instance,
                path);
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            await Assert.ThrowsExactlyAsync<IOException>(() => service.SearchInFolderAsync(request, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task UnknownSearchReturnsExpiredResult()
    {
        using MessageSearchService service = new(
            new TelegramClientOptions(),
            NullLogger<MessageSearchService>.Instance);

        FolderSearchResult result = await service.GetPageAsync("missing", 0, CancellationToken.None);

        Assert.AreEqual(FolderSearchStatus.CursorExpired, result.Status);
    }
}
