using PhotosSharp.Core.Auth;

namespace PhotosSharp.Core.Sync;

public interface ISyncService
{
    Task<SyncResult> FullSyncAsync(AuthSession session, bool downloadThumbnails = true, IProgress<SyncProgress>? progress = null, CancellationToken cancellationToken = default);

    Task<SyncResult> IncrementalSyncAsync(AuthSession session, bool downloadThumbnails = true, IProgress<SyncProgress>? progress = null, CancellationToken cancellationToken = default);
}
