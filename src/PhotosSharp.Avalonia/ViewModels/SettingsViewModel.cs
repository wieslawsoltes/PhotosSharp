using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Avalonia.Services;
using PhotosSharp.Core.Storage;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly IBlobCache _blobCache;
    private readonly IMetadataStore _metadataStore;
    private readonly ISessionState _sessionState;
    private readonly IConnectivityService _connectivity;
    private readonly Diagnostics.DiagnosticLogProvider _logProvider;

    [ObservableProperty] private string _headline = "Settings";
    [ObservableProperty] private string _cacheSummary = "Cache not measured yet.";
    [ObservableProperty] private string _syncSummary = "Sync state not loaded.";
    [ObservableProperty] private string _sessionSummary = "Not signed in.";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _connectivitySummary = "Online";

    public ObservableCollection<Diagnostics.DiagnosticLogEntry> Logs { get; } = new();

    public SettingsViewModel(IBlobCache blobCache, IMetadataStore metadataStore, ISessionState sessionState, IConnectivityService connectivity, Diagnostics.DiagnosticLogProvider logProvider)
    {
        _blobCache = blobCache;
        _metadataStore = metadataStore;
        _sessionState = sessionState;
        _connectivity = connectivity;
        _logProvider = logProvider;
        ConnectivitySummary = connectivity.IsOnline ? "Online" : "Offline";
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var size = await _blobCache.GetTotalSizeAsync(CancellationToken.None).ConfigureAwait(false);
            CacheSummary = $"Cache size: {FormatBytes(size)}";
            ConnectivitySummary = _connectivity.IsOnline ? "Online" : "Offline";
            RefreshLogs();

            if (_sessionState.CurrentSession is { } session)
            {
                SessionSummary = $"Session for {session.AccountId}, expires {session.ExpiresAt:g}";
                var sync = await _metadataStore.GetSyncStateAsync(session.AccountId, CancellationToken.None).ConfigureAwait(false);
                if (sync is null)
                {
                    SyncSummary = "No sync state saved yet.";
                }
                else
                {
                    SyncSummary = $"Albums token: {sync.AlbumsSyncToken ?? "none"}, Assets token: {sync.AssetsSyncToken ?? "none"}, Updated: {sync.UpdatedAtUtc:g}";
                }
            }
            else
            {
                SessionSummary = "Not signed in.";
                SyncSummary = "No sync state.";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await _blobCache.ClearAsync(CancellationToken.None).ConfigureAwait(false);
            CacheSummary = "Cache cleared.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size:0.##} {units[unit]}";
    }

    [RelayCommand]
    private void GoOffline()
    {
        _connectivity.GoOffline();
        ConnectivitySummary = "Offline";
    }

    [RelayCommand]
    private void GoOnline()
    {
        _connectivity.GoOnline();
        ConnectivitySummary = "Online";
    }

    [RelayCommand]
    private async Task ExportLogsAsync(string? folder = null)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var targetFolder = string.IsNullOrWhiteSpace(folder)
                ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                : folder;

            var fileName = $"PhotosSharp-logs-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.txt";
            var path = Path.Combine(targetFolder, fileName);

            var snapshot = _logProvider.GetSnapshot();
            var lines = snapshot.Select(e => $"{e.Timestamp:u} [{e.Level}] ({e.CorrelationId ?? "-"}) {e.Category}: {e.Message} {e.Exception}");

            Directory.CreateDirectory(targetFolder);
            await File.WriteAllLinesAsync(path, lines).ConfigureAwait(false);
            Logs.Add(new Diagnostics.DiagnosticLogEntry(DateTimeOffset.UtcNow, Microsoft.Extensions.Logging.LogLevel.Information, "Diagnostics", $"Exported logs to {path}", null, null, null));
        }
        catch (Exception ex)
        {
            Logs.Add(new Diagnostics.DiagnosticLogEntry(DateTimeOffset.UtcNow, Microsoft.Extensions.Logging.LogLevel.Error, "Diagnostics", "Failed to export logs", null, null, ex.Message));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RefreshLogs()
    {
        Logs.Clear();
        foreach (var entry in _logProvider.GetSnapshot())
        {
            Logs.Add(entry);
        }
    }
}
