using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Avalonia.Services;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class PhotosViewModel : ViewModelBase
{
    private readonly IPhotosService _photosService;
    private readonly ISessionState _sessionState;
    private readonly INavigationService _navigation;
    private readonly Func<DetailViewModel> _detailFactory;
    private readonly IMetadataStore _metadataStore;
    private readonly IConnectivityService _connectivity;
    private readonly ObservableCollection<PhotoItemViewModel> _photos = new();
    private CancellationTokenSource? _cts;

    [ObservableProperty] private string _headline = "Photos";
    [ObservableProperty] private string _status = "Load an album to view photos.";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _searchText = string.Empty;

    public IEnumerable<PhotoItemViewModel> FilteredPhotos => string.IsNullOrWhiteSpace(SearchText)
        ? _photos
        : _photos.Where(p => p.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

    public PhotosViewModel(IPhotosService photosService, ISessionState sessionState, INavigationService navigation, Func<DetailViewModel> detailFactory, IMetadataStore metadataStore, IConnectivityService connectivity)
    {
        _photosService = photosService;
        _sessionState = sessionState;
        _navigation = navigation;
        _detailFactory = detailFactory;
        _metadataStore = metadataStore;
        _connectivity = connectivity;
    }

    public void LoadAlbum(string albumId, string albumName)
    {
        _ = LoadAlbumInternalAsync(albumId, albumName);
    }

    private async Task LoadAlbumInternalAsync(string albumId, string albumName)
    {
        if (_sessionState.CurrentSession is null)
        {
            Status = "Please sign in.";
            return;
        }

        if (_sessionState.CurrentSession.IsExpired(DateTimeOffset.UtcNow))
        {
            Status = "Session expired. Please sign in again.";
            _sessionState.Clear();
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            IsLoading = true;
            Headline = albumName;
            Status = "Loading photos...";
            _photos.Clear();
            OnPropertyChanged(nameof(FilteredPhotos));

            if (_connectivity.IsOnline)
            {
                var page = await _photosService.GetAlbumAssetsAsync(_sessionState.CurrentSession, albumId, cancellationToken: token).ConfigureAwait(false);
                foreach (var asset in page.Items)
                {
                    var item = PhotoItemViewModel.FromAsset(asset.Id, asset.Filename ?? asset.Id, seed: asset.Id);
                    item.OpenCommand = OpenPhotoCommand;
                    _photos.Add(item);
                }

                Status = _photos.Count == 0 ? "No photos in this album." : $"Loaded {_photos.Count} photos. Fetching thumbnails...";
                OnPropertyChanged(nameof(FilteredPhotos));

                _ = Task.Run(() => WarmThumbnailsAsync(token), token);
            }
            else
            {
                var cached = await _metadataStore.GetAssetsAsync(_sessionState.CurrentSession.AccountId, token).ConfigureAwait(false);
                foreach (var asset in cached.Where(a => a.AlbumIds?.Contains(albumId, StringComparer.OrdinalIgnoreCase) == true))
                {
                    var item = PhotoItemViewModel.FromAsset(asset.Id, asset.Filename ?? asset.Id, seed: asset.Id);
                    item.IsCached = true;
                    item.Status = "Cached";
                    item.OpenCommand = OpenPhotoCommand;
                    _photos.Add(item);
                }

                Status = _photos.Count == 0 ? "Offline: no cached photos for this album." : $"Offline: showing {_photos.Count} cached photos.";
                OnPropertyChanged(nameof(FilteredPhotos));
            }
        }
        catch (TaskCanceledException)
        {
            Status = "Load canceled.";
        }
        catch (Exception ex)
        {
            if (ex is UnauthorizedAccessException)
            {
                Status = "Session expired. Please re-authenticate.";
                _sessionState.Clear();
            }
            else
            {
                Status = $"Failed to load photos: {ex.Message}";
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task WarmThumbnailsAsync(CancellationToken cancellationToken)
    {
        foreach (var photo in _photos)
        {
            await photo.SimulateLazyLoadAsync(cancellationToken).ConfigureAwait(false);
        }

        OnPropertyChanged(nameof(FilteredPhotos));
        Status = "Thumbnails ready.";
    }

    [RelayCommand]
    private void Cancel()
    {
        _cts?.Cancel();
    }

    [RelayCommand]
    private void OpenPhoto(PhotoItemViewModel? photo)
    {
        if (photo is null)
        {
            return;
        }

        var detail = _detailFactory();
        detail.LoadFromPhoto(photo, previous: this);
        _navigation.Navigate(detail);
    }

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(FilteredPhotos));
    }
}
