using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;
using PhotosSharp.Core.Download;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Http;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;

namespace PhotosSharp.Core.Tests.Storage;

public class StorageTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _cacheRoot;

    public StorageTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "photossharp-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
        _cacheRoot = Path.Combine(_tempRoot, "cache");
    }

    [Fact]
    public async Task SqliteMetadataStore_PersistsAlbumsAssetsAndSync()
    {
        var dbPath = Path.Combine(_tempRoot, "meta.db");
        await using var store = new SqliteMetadataStore(dbPath);
        await store.InitializeAsync(CancellationToken.None);

        var album = new Album("A1", "Recents", 2, "smart", "P1", DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(-1));
        await store.SaveAlbumsAsync("user@icloud.com", new[] { album }, "album-token", CancellationToken.None);

        var asset = new Asset(
            "P1",
            AssetType.Image,
            "IMG_0001.JPG",
            DateTimeOffset.UtcNow.AddDays(-2),
            DateTimeOffset.UtcNow.AddDays(-1),
            4000,
            3000,
            new[]
            {
                new MediaResource("R1", "original", new Uri("https://example.com/photo.jpg"), 1234, 4000, 3000, "abc", "sha1")
            },
            new[] { "A1" });

        await store.SaveAssetsAsync("user@icloud.com", new[] { asset }, "asset-token", CancellationToken.None);

        var albums = await store.GetAlbumsAsync("user@icloud.com", CancellationToken.None);
        Assert.Single(albums);
        Assert.Equal("Recents", albums[0].Name);

        var assets = await store.GetAssetsAsync("user@icloud.com", CancellationToken.None);
        Assert.Single(assets);
        var loaded = assets[0];
        Assert.Equal("IMG_0001.JPG", loaded.Filename);
        Assert.Equal(AssetType.Image, loaded.Type);
        Assert.Single(loaded.Resources);
        Assert.Equal("abc", loaded.Resources[0].Checksum);
        Assert.Single(loaded.AlbumIds!);
        Assert.Equal("A1", loaded.AlbumIds![0]);

        var sync = await store.GetSyncStateAsync("user@icloud.com", CancellationToken.None);
        Assert.NotNull(sync);
        Assert.Equal("album-token", sync!.AlbumsSyncToken);
        Assert.Equal("asset-token", sync.AssetsSyncToken);
    }

    [Fact]
    public async Task BlobCache_EvictsOldestWhenExceedingLimit()
    {
        var cache = new FileBlobCache(_cacheRoot, maxBytes: 1500);

        var descriptor1 = new BlobDescriptor("acct", "asset1", "thumb");
        await cache.WriteAsync(descriptor1, RandomStream(1000), CancellationToken.None);

        await Task.Delay(10); // ensure access times differ

        var descriptor2 = new BlobDescriptor("acct", "asset2", "thumb");
        await cache.WriteAsync(descriptor2, RandomStream(1000), CancellationToken.None);

        var total = await cache.GetTotalSizeAsync(CancellationToken.None);
        Assert.True(total <= 1500, $"Total size {total} should be within limit");

        var first = await cache.OpenReadAsync(descriptor1, CancellationToken.None);
        Assert.Null(first); // evicted

        var second = await cache.OpenReadAsync(descriptor2, CancellationToken.None);
        Assert.NotNull(second);
        second!.Dispose();
    }

    [Fact]
    public async Task DownloadService_DownloadsAndStoresWithChecksum()
    {
        var data = new byte[] { 1, 2, 3, 4 };
        var sha1 = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(data)).ToLowerInvariant();

        var handler = new SequenceHandler(new[]
        {
            new Fixture(HttpStatusCode.OK, new ByteArrayContent(data))
        });

        var factory = new TestClientFactory(handler);
        var cache = new FileBlobCache(_cacheRoot, maxBytes: 10_000);
        var service = new AppleDownloadService(factory, cache, NullLogger<AppleDownloadService>.Instance, new DownloadOptions(tempRoot: Path.Combine(_tempRoot, "temp")));

        var session = BuildSession();
        var resource = new MediaResource("res1", "original", new Uri("https://example.com/photo.jpg"), data.Length, null, null, sha1, "sha1");
        var descriptor = new BlobDescriptor("acct", "asset1", "orig");

        var result = await service.DownloadAsync(session, descriptor, resource, cancellationToken: CancellationToken.None);

        Assert.True(File.Exists(result.Location.Path));
        Assert.Equal(data.Length, new FileInfo(result.Location.Path).Length);

        await using var stream = await cache.OpenReadAsync(descriptor, CancellationToken.None);
        Assert.NotNull(stream);
        using var ms = new MemoryStream();
        await stream!.CopyToAsync(ms);
        Assert.Equal(data, ms.ToArray());
    }

    [Fact]
    public async Task DownloadService_ResumesPartialDownload()
    {
        var tempRoot = Path.Combine(_tempRoot, "temp");
        var cache = new FileBlobCache(_cacheRoot, maxBytes: 10_000);
        var descriptor = new BlobDescriptor("acct", "asset2", "orig");
        var tempPath = Path.Combine(tempRoot, descriptor.AccountId, descriptor.AssetId, $"{descriptor.Variant}.part");

        Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);
        await File.WriteAllBytesAsync(tempPath, new byte[] { 1, 2, 3 });

        var handler = new SequenceHandler(new[]
        {
            new Fixture(HttpStatusCode.PartialContent, new ByteArrayContent(new byte[] { 4, 5, 6 }), "bytes 3-5/6")
        });

        var factory = new TestClientFactory(handler);
        var service = new AppleDownloadService(factory, cache, NullLogger<AppleDownloadService>.Instance, new DownloadOptions(tempRoot: tempRoot));

        var session = BuildSession();
        var resource = new MediaResource("res2", "original", new Uri("https://example.com/photo2.jpg"), 6, null, null, null, null);

        var result = await service.DownloadAsync(session, descriptor, resource, cancellationToken: CancellationToken.None);

        await using var stream = await cache.OpenReadAsync(descriptor, CancellationToken.None);
        Assert.NotNull(stream);
        using var ms = new MemoryStream();
        await stream!.CopyToAsync(ms);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6 }, ms.ToArray());
    }

    [Fact]
    public async Task DownloadService_ThrowsOnChecksumMismatch()
    {
        var data = new byte[] { 1, 2, 3 };
        var handler = new SequenceHandler(new[]
        {
            new Fixture(HttpStatusCode.OK, new ByteArrayContent(data))
        });

        var factory = new TestClientFactory(handler);
        var cache = new FileBlobCache(_cacheRoot, maxBytes: 10_000);
        var service = new AppleDownloadService(factory, cache, NullLogger<AppleDownloadService>.Instance, new DownloadOptions(tempRoot: Path.Combine(_tempRoot, "temp3")));

        var session = BuildSession();
        var resource = new MediaResource("res3", "original", new Uri("https://example.com/photo3.jpg"), data.Length, null, null, "deadbeef", "sha1");
        var descriptor = new BlobDescriptor("acct", "asset3", "orig");

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await service.DownloadAsync(session, descriptor, resource, cancellationToken: CancellationToken.None));
    }

    private static AuthSession BuildSession()
    {
        var cookies = new CookieContainer();
        cookies.Add(new Cookie("X_APPLE_WEB_KB", "kb", "/", ".icloud.com"));
        return new AuthSession("acct", "123", cookies, DateTimeOffset.UtcNow.AddHours(1), null, new Uri("https://p01-photosws.icloud.com/"));
    }

    private sealed record Fixture(HttpStatusCode Status, HttpContent Content, string? ContentRange = null);

    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly Queue<Fixture> _fixtures;

        public SequenceHandler(IEnumerable<Fixture> fixtures)
        {
            _fixtures = new Queue<Fixture>(fixtures);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_fixtures.Count == 0)
            {
                throw new InvalidOperationException("No fixture responses configured.");
            }

            var fixture = _fixtures.Dequeue();

            if (fixture.ContentRange is not null)
            {
                fixture.Content.Headers.ContentRange = ContentRangeHeaderValue.Parse(fixture.ContentRange);
            }

            var response = new HttpResponseMessage(fixture.Status)
            {
                Content = fixture.Content
            };

            if (request.Headers.Range is not null)
            {
                response.RequestMessage = request;
            }

            return Task.FromResult(response);
        }
    }

    private sealed class TestClientFactory : IAppleHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public TestClientFactory(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient Create(CookieContainer cookieContainer)
        {
            return new HttpClient(_handler, disposeHandler: false);
        }
    }

    private static Stream RandomStream(int bytes)
    {
        var data = new byte[bytes];
        Random.Shared.NextBytes(data);
        return new MemoryStream(data);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
