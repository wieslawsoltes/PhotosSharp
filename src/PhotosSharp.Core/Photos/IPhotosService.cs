using PhotosSharp.Core.Auth;

namespace PhotosSharp.Core.Photos;

public interface IPhotosService
{
    Task<SyncPage<Album>> GetAlbumsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default);

    Task<SyncPage<Asset>> GetAssetsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default);

    Task<Asset?> GetAssetDetailsAsync(AuthSession session, string assetId, CancellationToken cancellationToken = default);

    Task<SyncPage<Asset>> GetAlbumAssetsAsync(AuthSession session, string albumId, PagingOptions? options = null, CancellationToken cancellationToken = default);
}
