using System;
using System.Threading.Tasks;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class AlbumsViewModel : IDisposable, IAsyncDisposable
{
    public void Dispose()
    {
        _autoRefreshCts.Cancel();
        _autoRefreshCts.Dispose();
        _cts?.Cancel();
        _autoRefreshTask.GetAwaiter().GetResult();
    }

    public ValueTask DisposeAsync()
    {
        _autoRefreshCts.Cancel();
        _cts?.Cancel();
        return new ValueTask(_autoRefreshTask);
    }
}
