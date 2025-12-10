namespace PhotosSharp.Core.Storage;

public sealed record BlobDescriptor(string AccountId, string AssetId, string Variant);

public sealed record BlobLocation(string Path, long SizeBytes, DateTimeOffset LastAccessedUtc);

public sealed record BlobWriteResult(BlobDescriptor Descriptor, BlobLocation Location);

public sealed record SyncState(string AccountId, string? AlbumsSyncToken, string? AssetsSyncToken, DateTimeOffset UpdatedAtUtc);
