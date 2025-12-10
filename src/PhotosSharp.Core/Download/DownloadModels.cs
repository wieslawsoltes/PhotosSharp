using PhotosSharp.Core.Storage;

namespace PhotosSharp.Core.Download;

public sealed record DownloadProgress(long BytesReceived, long? TotalBytes);

public sealed record DownloadRequest(Storage.BlobDescriptor Descriptor, Photos.MediaResource Resource);

public sealed class DownloadOptions
{
    public DownloadOptions(int maxRetries = 3, TimeSpan? initialRetryDelay = null, TimeSpan? maxRetryDelay = null, int bufferSize = 64 * 1024, string? tempRoot = null)
    {
        MaxRetries = maxRetries;
        InitialRetryDelay = initialRetryDelay ?? TimeSpan.FromMilliseconds(500);
        MaxRetryDelay = maxRetryDelay ?? TimeSpan.FromSeconds(8);
        BufferSize = bufferSize;
        TempRoot = tempRoot ?? Path.Combine(Path.GetTempPath(), "PhotosSharp", "downloads");
    }

    public int MaxRetries { get; }
    public TimeSpan InitialRetryDelay { get; }
    public TimeSpan MaxRetryDelay { get; }
    public int BufferSize { get; }
    public string TempRoot { get; }
}
