using Microsoft.Extensions.Logging;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Download;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;

namespace PhotosSharp.Core.Sync;

/// <summary>
/// Coordinates metadata sync and optional thumbnail downloads.
/// </summary>
public sealed class SyncService : ISyncService
{
    private readonly IPhotosService _photosService;
    private readonly IMetadataStore _metadataStore;
    private readonly IDownloadService _downloadService;
    private readonly ILogger<SyncService> _logger;

    public SyncService(IPhotosService photosService, IMetadataStore metadataStore, IDownloadService downloadService, ILogger<SyncService> logger)
    {
        _photosService = photosService;
        _metadataStore = metadataStore;
        _downloadService = downloadService;
        _logger = logger;
    }

    public async Task<SyncResult> FullSyncAsync(AuthSession session, bool downloadThumbnails = true, IProgress<SyncProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, Logging.LogContext.NewCorrelationId(), session.AccountId);
        progress?.Report(new SyncProgress(0, "Starting full sync"));
        var albumsToken = await SyncAlbumsAsync(session, null, progress, cancellationToken).ConfigureAwait(false);
        var assetsToken = await SyncAssetsAsync(session, null, downloadThumbnails, progress, cancellationToken).ConfigureAwait(false);
        return new SyncResult(albumsToken.Count, assetsToken.Count, albumsToken.SyncToken, assetsToken.SyncToken);
    }

    public async Task<SyncResult> IncrementalSyncAsync(AuthSession session, bool downloadThumbnails = true, IProgress<SyncProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, Logging.LogContext.NewCorrelationId(), session.AccountId);
        progress?.Report(new SyncProgress(0, "Starting incremental sync"));
        var syncState = await _metadataStore.GetSyncStateAsync(session.AccountId, cancellationToken).ConfigureAwait(false);
        var albumsToken = await SyncAlbumsAsync(session, syncState?.AlbumsSyncToken, progress, cancellationToken).ConfigureAwait(false);
        var assetsToken = await SyncAssetsAsync(session, syncState?.AssetsSyncToken, downloadThumbnails, progress, cancellationToken).ConfigureAwait(false);
        return new SyncResult(albumsToken.Count, assetsToken.Count, albumsToken.SyncToken, assetsToken.SyncToken);
    }

    private async Task<(int Count, string? SyncToken)> SyncAlbumsAsync(AuthSession session, string? syncToken, IProgress<SyncProgress>? progress, CancellationToken cancellationToken)
    {
        var total = 0;
        string? lastToken = null;
        string? cursor = null;
        const double albumsWeight = 0.3;

        do
        {
            var page = await _photosService.GetAlbumsAsync(session, new PagingOptions(Cursor: cursor, SyncToken: syncToken), cancellationToken).ConfigureAwait(false);
            cursor = page.NextCursor;
            lastToken = page.SyncToken ?? lastToken;

            if (page.Items.Count > 0)
            {
                await _metadataStore.SaveAlbumsAsync(session.AccountId, page.Items, lastToken, cancellationToken).ConfigureAwait(false);
                total += page.Items.Count;
                progress?.Report(new SyncProgress(Math.Min(albumsWeight, albumsWeight * (total / (double)(total + 20))), "Synced albums"));
            }
        }
        while (!string.IsNullOrEmpty(cursor));

        progress?.Report(new SyncProgress(albumsWeight, "Albums synced"));
        return (total, lastToken);
    }

    private async Task<(int Count, string? SyncToken)> SyncAssetsAsync(AuthSession session, string? syncToken, bool downloadThumbnails, IProgress<SyncProgress>? progress, CancellationToken cancellationToken)
    {
        var total = 0;
        string? lastToken = null;
        string? cursor = null;
        var processedAssets = 0;
        var downloadedThumbs = 0;
        const double assetsWeight = 0.5;
        const double thumbsWeight = 0.2;

        do
        {
            var page = await _photosService.GetAssetsAsync(session, new PagingOptions(Cursor: cursor, SyncToken: syncToken), cancellationToken).ConfigureAwait(false);
            cursor = page.NextCursor;
            lastToken = page.SyncToken ?? lastToken;

            if (page.Items.Count > 0)
            {
                await _metadataStore.SaveAssetsAsync(session.AccountId, page.Items, lastToken, cancellationToken).ConfigureAwait(false);
                total += page.Items.Count;
                processedAssets += page.Items.Count;
                progress?.Report(new SyncProgress(0.3 + assetsWeight * (processedAssets / (double)(processedAssets + 50)), "Synced photo metadata"));

                if (downloadThumbnails)
                {
                    downloadedThumbs += await DownloadThumbnailsAsync(session, page.Items, cancellationToken).ConfigureAwait(false);
                    progress?.Report(new SyncProgress(0.3 + assetsWeight + thumbsWeight * (downloadedThumbs / (double)(downloadedThumbs + 50)), "Downloaded thumbnails"));
                }
            }
        }
        while (!string.IsNullOrEmpty(cursor));

        progress?.Report(new SyncProgress(0.3 + assetsWeight + thumbsWeight, "Sync complete"));
        return (total, lastToken);
    }

    private async Task<int> DownloadThumbnailsAsync(AuthSession session, IReadOnlyList<Asset> assets, CancellationToken cancellationToken)
    {
        var downloaded = 0;
        foreach (var asset in assets)
        {
            var thumb = ChooseThumbnailResource(asset.Resources);
            if (thumb is null)
            {
                continue;
            }

            var descriptor = new BlobDescriptor(session.AccountId, asset.Id, "thumb");

            try
            {
                await _downloadService.DownloadAsync(session, descriptor, thumb, cancellationToken: cancellationToken).ConfigureAwait(false);
                downloaded++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to download thumbnail for asset {AssetId}.", asset.Id);
            }
        }

        return downloaded;
    }

    private static MediaResource? ChooseThumbnailResource(IReadOnlyList<MediaResource> resources)
    {
        if (resources.Count == 0)
        {
            return null;
        }

        // Prefer explicit thumbnail-like types, otherwise smallest by size but skip originals if known.
        var thumb = resources
            .Where(r =>
                r.ResourceType.Contains("thumb", StringComparison.OrdinalIgnoreCase) ||
                r.ResourceType.Contains("preview", StringComparison.OrdinalIgnoreCase) ||
                r.ResourceType.Contains("square", StringComparison.OrdinalIgnoreCase) ||
                r.ResourceType.Contains("mini", StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Size ?? long.MaxValue)
            .FirstOrDefault();

        if (thumb is not null)
        {
            return thumb;
        }

        return resources
            .Where(r => !r.ResourceType.Contains("original", StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Size ?? long.MaxValue)
            .FirstOrDefault()
            ?? resources.OrderBy(r => r.Size ?? long.MaxValue).FirstOrDefault();
    }
}
