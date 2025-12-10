using System.Collections.Concurrent;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Download;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;

namespace PhotosSharp.Avalonia.Services;

/// <summary>
/// Wraps a download service to queue downloads while offline and resume when online.
/// </summary>
public sealed class DownloadQueueService : IDownloadService, IDisposable
{
    private readonly IDownloadService _inner;
    private readonly IConnectivityService _connectivity;
    private readonly ConcurrentQueue<QueueItem> _queue = new();
    private readonly SemaphoreSlim _workerSemaphore = new(1, 1);
    private bool _disposed;

    private sealed record QueueItem(AuthSession Session, BlobDescriptor Descriptor, MediaResource Resource, IProgress<DownloadProgress>? Progress, TaskCompletionSource<BlobWriteResult> Tcs, CancellationTokenRegistration Registration);

    public DownloadQueueService(IDownloadService inner, IConnectivityService connectivity)
    {
        _inner = inner;
        _connectivity = connectivity;
        _connectivity.OnlineChanged += ConnectivityOnlineChanged;
    }

    public Task<BlobWriteResult> DownloadAsync(AuthSession session, BlobDescriptor descriptor, MediaResource resource, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_connectivity.IsOnline)
        {
            return _inner.DownloadAsync(session, descriptor, resource, progress, cancellationToken);
        }

        var tcs = new TaskCompletionSource<BlobWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = cancellationToken.Register(() =>
        {
            tcs.TrySetCanceled(cancellationToken);
        });

        _queue.Enqueue(new QueueItem(session, descriptor, resource, progress, tcs, registration));
        return tcs.Task;
    }

    private void ConnectivityOnlineChanged(object? sender, bool online)
    {
        if (online)
        {
            _ = ProcessQueueAsync();
        }
    }

    private async Task ProcessQueueAsync()
    {
        if (!_connectivity.IsOnline)
        {
            return;
        }

        if (!await _workerSemaphore.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            while (_connectivity.IsOnline && _queue.TryDequeue(out var item))
            {
                if (item.Tcs.Task.IsCanceled)
                {
                    item.Registration.Dispose();
                    continue;
                }

                try
                {
                    var result = await _inner.DownloadAsync(item.Session, item.Descriptor, item.Resource, item.Progress).ConfigureAwait(false);
                    item.Tcs.TrySetResult(result);
                }
                catch (Exception ex)
                {
                    item.Tcs.TrySetException(ex);
                }
                finally
                {
                    item.Registration.Dispose();
                }
            }
        }
        finally
        {
            _workerSemaphore.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _connectivity.OnlineChanged -= ConnectivityOnlineChanged;
        _workerSemaphore.Dispose();
        _disposed = true;
    }
}
