using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;

namespace PhotosSharp.Core.Download;

public interface IDownloadService
{
    Task<BlobWriteResult> DownloadAsync(AuthSession session, BlobDescriptor descriptor, MediaResource resource, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default);
}
