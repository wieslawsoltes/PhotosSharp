namespace PhotosSharp.Core.Sync;

public sealed record SyncResult(int AlbumsSynced, int AssetsSynced, string? AlbumsSyncToken, string? AssetsSyncToken);

public sealed record SyncProgress(double Value, string Stage);
