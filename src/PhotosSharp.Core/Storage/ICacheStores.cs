using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Photos;

namespace PhotosSharp.Core.Storage;

public interface IMetadataStore : IAsyncDisposable
{
    Task InitializeAsync(CancellationToken cancellationToken);

    Task SaveAlbumsAsync(string accountId, IEnumerable<Album> albums, string? syncToken, CancellationToken cancellationToken);

    Task SaveAssetsAsync(string accountId, IEnumerable<Asset> assets, string? syncToken, CancellationToken cancellationToken);

    Task<IReadOnlyList<Album>> GetAlbumsAsync(string accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Asset>> GetAssetsAsync(string accountId, CancellationToken cancellationToken);

    Task<SyncState?> GetSyncStateAsync(string accountId, CancellationToken cancellationToken);
}

public interface IBlobCache
{
    Task<BlobWriteResult> WriteAsync(BlobDescriptor descriptor, Stream content, CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(BlobDescriptor descriptor, CancellationToken cancellationToken);

    Task<long> GetTotalSizeAsync(CancellationToken cancellationToken);

    Task<long> EvictIfNeededAsync(CancellationToken cancellationToken);

    Task ClearAsync(CancellationToken cancellationToken);
}
