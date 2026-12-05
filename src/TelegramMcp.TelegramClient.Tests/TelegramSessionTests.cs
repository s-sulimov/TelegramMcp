namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using WTelegram;

[TestClass]
public sealed class TelegramSessionTests
{
    [TestMethod]
    public void ClientUsesDefaultConfigurationForOptionalValues()
    {
        using FolderMessageSearchService service = new(new TelegramClientOptions
        {
            ApiId = 123,
            ApiHash = "00000000000000000000000000000000",
        });
        using MemoryStream session = new();
        using Client client = new(service.ConfigureClient, session);

        Assert.AreEqual(0L, client.UserId);
        Assert.IsNull(service.ConfigureClient("session_key"));
        Assert.IsNull(service.ConfigureClient("server_address"));
    }

    [TestMethod]
    public void ClientDoesNotRequestInteractiveCredentials()
    {
        using FolderMessageSearchService service = new(new TelegramClientOptions());

        Assert.AreEqual(string.Empty, service.ConfigureClient("verification_code"));
        Assert.AreEqual(string.Empty, service.ConfigureClient("email_verification_code"));
        Assert.AreEqual(string.Empty, service.ConfigureClient("password"));
    }

    [TestMethod]
    public async Task MissingSessionFailsWithoutCreatingFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        using FolderMessageSearchService service = new(new TelegramClientOptions { SessionPathName = path });
        FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

        FolderSearchResult result = await service.SearchAsync(request, CancellationToken.None);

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
            FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = 123,
                ApiHash = "00000000000000000000000000000000",
                SessionPathName = path,
            });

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
            ApiId = 123,
            ApiHash = "00000000000000000000000000000000",
            SessionPathName = path,
        };
        try
        {
            using (Client client = new(what => what switch
            {
                "api_id" => "123",
                "api_hash" => options.ApiHash,
                "session_pathname" => path,
                _ => null,
            }))
            {
                Assert.AreEqual(0L, client.UserId);
            }

            Assert.IsTrue(File.Exists(path));
            using FolderMessageSearchService service = new(options);
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);
            FolderSearchResult result = await service.SearchAsync(request, CancellationToken.None);
            Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);

            FolderSearchResult retry = await service.SearchAsync(request, CancellationToken.None);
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
                "api_id" => "123",
                "api_hash" => apiHash,
                "session_pathname" => path,
                _ => null,
            }))
            {
                Assert.AreEqual(0L, client.UserId);
            }

            using FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = 123,
                ApiHash = $" \t{apiHash}\r\n",
                SessionPathName = path,
            });
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            FolderSearchResult result = await service.SearchAsync(request, CancellationToken.None);

            Assert.AreEqual(FolderSearchStatus.NotAuthorized, result.Status);
            Assert.AreEqual(apiHash, service.ConfigureClient("api_hash"));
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

            using FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = 123,
                ApiHash = apiHash,
                SessionPathName = path,
            });
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            FolderSearchResult first = await service.SearchAsync(request, CancellationToken.None);
            FolderSearchResult second = await service.SearchAsync(request, CancellationToken.None);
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
    [DataRow(0)]
    [DataRow(-1)]
    public async Task InvalidApiIdReturnsConfigurationError(int apiId)
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegram-test-{Guid.NewGuid():N}.session");
        try
        {
            using (File.Create(path))
            {
            }

            using FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = apiId,
                ApiHash = "00000000000000000000000000000000",
                SessionPathName = path,
            });
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            FolderSearchResult result = await service.SearchAsync(request, CancellationToken.None);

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
            using FolderMessageSearchService service = new(new TelegramClientOptions
            {
                ApiId = 123,
                ApiHash = "00000000000000000000000000000000",
                SessionPathName = path,
            });
            FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

            await Assert.ThrowsExactlyAsync<IOException>(() => service.SearchAsync(request, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public async Task UnknownSearchReturnsExpiredResult()
    {
        using FolderMessageSearchService service = new(new TelegramClientOptions());

        FolderSearchResult result = await service.GetPageAsync("missing", 0, CancellationToken.None);

        Assert.AreEqual(FolderSearchStatus.CursorExpired, result.Status);
    }

    [TestMethod]
    public async Task CachedPagesUseOriginalPageSizeAndTextLimit()
    {
        using FolderMessageSearchService service = new(new TelegramClientOptions());
        FoundMessage[] messages =
        [
            new("https://t.me/channel/1", "channel", DateTimeOffset.UnixEpoch, "first", []),
            new("https://t.me/channel/2", "channel", DateTimeOffset.UnixEpoch, "second", []),
            new("https://t.me/channel/3", "channel", DateTimeOffset.UnixEpoch, "third", []),
            new("https://t.me/channel/4", "channel", DateTimeOffset.UnixEpoch, "fourth", []),
            new("https://t.me/channel/5", "channel", DateTimeOffset.UnixEpoch, "fifth", []),
        ];
        FolderMessageSearchService.CachedSearch cached = new("id", messages, [], false, true, 2, 3);
        service.Store("id", cached);

        FolderSearchResult first = await service.GetPageAsync("id", 0, CancellationToken.None);
        FolderSearchResult second = await service.GetPageAsync("id", 2, CancellationToken.None);
        FolderSearchResult last = await service.GetPageAsync("id", 4, CancellationToken.None);

        Assert.IsNotNull(first.Page);
        Assert.IsNotNull(second.Page);
        Assert.IsNotNull(last.Page);
        Assert.HasCount(2, first.Page.Messages);
        Assert.AreEqual("first", first.Page.Messages[0].Text);
        Assert.AreEqual("second", first.Page.Messages[1].Text);
        Assert.HasCount(2, second.Page.Messages);
        Assert.AreEqual("third", second.Page.Messages[0].Text);
        Assert.AreEqual("fourth", second.Page.Messages[1].Text);
        Assert.AreEqual("fifth", last.Page.Messages.Single().Text);
        Assert.AreEqual(2, second.Page.Offset);
        Assert.AreEqual(3, first.Page.MaxTextLength);
        Assert.AreEqual(3, second.Page.MaxTextLength);
        Assert.AreEqual(3, last.Page.MaxTextLength);
    }
}
