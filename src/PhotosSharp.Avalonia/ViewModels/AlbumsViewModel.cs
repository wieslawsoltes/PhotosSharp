using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Core.Photos;
using PhotosSharp.Avalonia.Services;
using System.Collections.ObjectModel;
using PhotosSharp.Core.Storage;
using PhotosSharp.Core.Sync;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class AlbumsViewModel : ViewModelBase
{
    private readonly IPhotosService _photosService;
    private readonly ISessionState _sessionState;
    private readonly IMetadataStore _metadataStore;
    private readonly IConnectivityService _connectivity;
    private readonly INavigationService _navigation;
    private readonly Func<PhotosViewModel> _photosFactory;
    private readonly Func<ISyncService> _syncFactory;
    private readonly ObservableCollection<AlbumItemViewModel> _albums = new();
    private CancellationTokenSource? _cts;
    private readonly CancellationTokenSource _autoRefreshCts = new();
    private readonly Task _autoRefreshTask;

    [ObservableProperty]
    private string _headline = "Albums";

    [ObservableProperty]
    private string _summary = "Albums will appear here after syncing.";

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private double _syncProgress;

    [ObservableProperty]
    private bool _isSyncing;

    public IEnumerable<AlbumItemViewModel> FilteredAlbums => string.IsNullOrWhiteSpace(SearchText)
        ? _albums
        : _albums.Where(a => a.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

    public AlbumsViewModel(IPhotosService photosService, ISessionState sessionState, IMetadataStore metadataStore, IConnectivityService connectivity, INavigationService navigation, Func<PhotosViewModel> photosFactory, Func<ISyncService> syncFactory)
    {
        _photosService = photosService;
        _sessionState = sessionState;
        _metadataStore = metadataStore;
        _connectivity = connectivity;
        _navigation = navigation;
        _photosFactory = photosFactory;
        _syncFactory = syncFactory;

        _autoRefreshTask = RunAutoRefreshLoopAsync(_autoRefreshCts.Token);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_sessionState.CurrentSession is null)
        {
            Summary = "Please sign in first.";
            return;
        }

        if (_sessionState.CurrentSession.IsExpired(DateTimeOffset.UtcNow))
        {
            Summary = "Session expired. Please sign in again.";
            _sessionState.Clear();
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        try
        {
            Summary = _connectivity.IsOnline ? "Syncing albums..." : "Offline: loading cached albums...";
            _albums.Clear();
            OnPropertyChanged(nameof(FilteredAlbums));

            if (_connectivity.IsOnline)
            {
                await RunSyncAsync(_cts.Token).ConfigureAwait(false);
            }
            else
            {
                var cached = await _metadataStore.GetAlbumsAsync(_sessionState.CurrentSession.AccountId, _cts.Token).ConfigureAwait(false);
                foreach (var album in cached)
                {
                    var vm = AlbumItemViewModel.FromAlbum(album);
                    vm.OpenCommand = OpenAlbumCommand;
                    _albums.Add(vm);
                }

                Summary = _albums.Count == 0 ? "Offline: no cached albums." : $"Offline: showing {_albums.Count} cached albums.";
            }

            OnPropertyChanged(nameof(FilteredAlbums));
        }
        catch (TaskCanceledException)
        {
            Summary = "Load canceled.";
        }
        catch (Exception ex)
        {
            if (ex is UnauthorizedAccessException)
            {
                Summary = "Session expired. Please sign in again.";
                _sessionState.Clear();
            }
            else
            {
                Summary = $"Failed to load albums: {ex.Message}";
            }
        }
    }

    private async Task RunSyncAsync(CancellationToken cancellationToken)
    {
        var sync = _syncFactory();
        IsSyncing = true;
        SyncProgress = 0;

        try
        {
            // Two-stage progress (albums + assets) roughly weighted.
            Summary = "Syncing albums and photos...";
            var progress = new Progress<SyncProgress>(p =>
            {
                SyncProgress = p.Value;
                Summary = p.Stage;
            });
            var result = await sync.IncrementalSyncAsync(_sessionState.CurrentSession!, downloadThumbnails: false, progress: progress, cancellationToken: cancellationToken).ConfigureAwait(false);

            var cached = await _metadataStore.GetAlbumsAsync(_sessionState.CurrentSession!.AccountId, cancellationToken).ConfigureAwait(false);
            foreach (var album in cached)
            {
                var vm = AlbumItemViewModel.FromAlbum(album);
                vm.OpenCommand = OpenAlbumCommand;
                _albums.Add(vm);
            }

            Summary = _albums.Count == 0 ? "No albums found after sync." : $"Synced {_albums.Count} albums. Photos synced: {result.AssetsSynced}.";
            OnPropertyChanged(nameof(FilteredAlbums));
        }
        finally
        {
            IsSyncing = false;
        }
    }

    private async Task AutoRefreshAsync()
    {
        // lightweight jitter
        var jitterMs = Random.Shared.Next(0, 30_000);
        await Task.Delay(jitterMs).ConfigureAwait(false);

        if (_sessionState.CurrentSession is null || !_connectivity.IsOnline)
        {
            return;
        }

        try
        {
            await RefreshAsync().ConfigureAwait(false);
        }
        catch
        {
            // ignore auto refresh failures
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(FilteredAlbums));
    }

    [RelayCommand]
    private void OpenAlbum(AlbumItemViewModel? album)
    {
        if (album is null)
        {
            return;
        }

        var photosVm = _photosFactory();
        photosVm.LoadAlbum(album.Id, album.Name);
        _navigation.Navigate(photosVm);
    }
}
