using System.Threading;
using System.Threading.Tasks;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class AlbumsViewModel
{
    private async Task RunAutoRefreshLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                try
                {
                    await AutoRefreshAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // ignore cancellations
                }
                catch
                {
                    // ignore background failures
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
