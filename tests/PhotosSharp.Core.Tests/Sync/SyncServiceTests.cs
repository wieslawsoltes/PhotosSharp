using Microsoft.Extensions.Logging.Abstractions;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Download;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;
using PhotosSharp.Core.Sync;
using System.Net;

namespace PhotosSharp.Core.Tests.Sync;

public class SyncServiceTests
{
    [Fact]
    public async Task FullSync_SavesAlbumsAssetsAndDownloadsThumbs()
    {
        var session = new AuthSession("acct", "dsid", new CookieContainer(), DateTimeOffset.UtcNow.AddHours(1), "trust", new Uri("https://example.com"));
        var photos = new StubPhotosService();
        var metadata = new StubMetadataStore();
        var downloader = new StubDownloadService();
        var sync = new SyncService(photos, metadata, downloader, NullLogger<SyncService>.Instance);

        var result = await sync.FullSyncAsync(session, downloadThumbnails: true, progress: null, cancellationToken: CancellationToken.None);

        Assert.Equal(2, result.AlbumsSynced);
        Assert.Equal(2, result.AssetsSynced);
        Assert.Equal("albums-token", result.AlbumsSyncToken);
        Assert.Equal("assets-token", result.AssetsSyncToken);
        Assert.Equal(2, metadata.AlbumsSaved.Count);
        Assert.Equal(2, metadata.AssetsSaved.Count);
        Assert.Equal(2, downloader.Downloads.Count);
    }

    [Fact]
    public async Task IncrementalSync_UsesStoredTokens()
    {
        var session = new AuthSession("acct", "dsid", new CookieContainer(), DateTimeOffset.UtcNow.AddHours(1), "trust", new Uri("https://example.com"));
        var photos = new StubPhotosService();
        var metadata = new StubMetadataStore
        {
            SyncState = new SyncState("acct", "prev-albums", "prev-assets", DateTimeOffset.UtcNow.AddMinutes(-10))
        };
        var downloader = new StubDownloadService();
        var sync = new SyncService(photos, metadata, downloader, NullLogger<SyncService>.Instance);

        var result = await sync.IncrementalSyncAsync(session, downloadThumbnails: false, progress: null, cancellationToken: CancellationToken.None);

        Assert.Equal("albums-token", result.AlbumsSyncToken);
        Assert.Equal("assets-token", result.AssetsSyncToken);
        Assert.Equal(2, metadata.AlbumsSaved.Count);
        Assert.Empty(downloader.Downloads); // thumbnails disabled
    }

    private sealed class StubPhotosService : IPhotosService
    {
        public Task<SyncPage<Album>> GetAlbumsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default)
        {
            var items = new List<Album>
            {
                new("A1", "One", 1, null, null, null, null),
                new("A2", "Two", 1, null, null, null, null)
            };
            return Task.FromResult(new SyncPage<Album>(items, null, "albums-token"));
        }

        public Task<SyncPage<Asset>> GetAssetsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default)
        {
            var items = new List<Asset>
            {
                new("P1", AssetType.Image, "p1.jpg", null, null, null, null, new []{ new MediaResource("r1","thumb", new Uri("https://example.com/p1.jpg"), 100,null,null,"abc","sha1")}),
                new("P2", AssetType.Image, "p2.jpg", null, null, null, null, new []{ new MediaResource("r2","thumb", new Uri("https://example.com/p2.jpg"), 100,null,null,"abc","sha1")}),
            };
            return Task.FromResult(new SyncPage<Asset>(items, null, "assets-token"));
        }

        public Task<SyncPage<Asset>> GetAlbumAssetsAsync(AuthSession session, string albumId, PagingOptions? options = null, CancellationToken cancellationToken = default)
        {
            return GetAssetsAsync(session, options, cancellationToken);
        }

        public Task<Asset?> GetAssetDetailsAsync(AuthSession session, string assetId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Asset?>(null);
        }
    }

    private sealed class StubMetadataStore : IMetadataStore
    {
        public List<Album> AlbumsSaved { get; } = new();
        public List<Asset> AssetsSaved { get; } = new();
        public SyncState? SyncState { get; set; }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAlbumsAsync(string accountId, IEnumerable<Album> albums, string? syncToken, CancellationToken cancellationToken)
        {
            AlbumsSaved.AddRange(albums);
            SyncState = new SyncState(accountId, syncToken, SyncState?.AssetsSyncToken, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        }

        public Task SaveAssetsAsync(string accountId, IEnumerable<Asset> assets, string? syncToken, CancellationToken cancellationToken)
        {
            AssetsSaved.AddRange(assets);
            SyncState = new SyncState(accountId, SyncState?.AlbumsSyncToken, syncToken, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Album>> GetAlbumsAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Album>>(AlbumsSaved);
        public Task<IReadOnlyList<Asset>> GetAssetsAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Asset>>(AssetsSaved);
        public Task<SyncState?> GetSyncStateAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult(SyncState);
    }

    private sealed class StubDownloadService : IDownloadService
    {
        public List<BlobDescriptor> Downloads { get; } = new();

        public Task<BlobWriteResult> DownloadAsync(AuthSession session, BlobDescriptor descriptor, MediaResource resource, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Downloads.Add(descriptor);
            return Task.FromResult(new BlobWriteResult(descriptor, new BlobLocation("path", 0, DateTimeOffset.UtcNow)));
        }
    }
}
