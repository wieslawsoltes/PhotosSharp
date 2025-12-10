using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Avalonia.Services;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class DetailViewModel : ViewModelBase
{
    private readonly INavigationService _navigation;
    private ViewModelBase? _previous;

    [ObservableProperty] private string _title = "Photo";
    [ObservableProperty] private string _subtitle = string.Empty;
    [ObservableProperty] private string _metadata = string.Empty;
    [ObservableProperty] private bool _isVideo;
    [ObservableProperty] private double _zoom = 1.0;
    [ObservableProperty] private string _status = "Ready";

    public DetailViewModel(INavigationService navigation)
    {
        _navigation = navigation;
    }

    public void LoadFromPhoto(PhotoItemViewModel photo, ViewModelBase? previous)
    {
        _previous = previous;
        Title = photo.Name;
        Subtitle = photo.Status;
        Metadata = $"Id: {photo.Id}\nStatus: {photo.Status}\nCached: {photo.IsCached}\n";
        IsVideo = photo.Name.EndsWith(".mov", StringComparison.OrdinalIgnoreCase) || photo.Name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(Zoom + 0.25, 5.0);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(Zoom - 0.25, 0.25);

    [RelayCommand]
    private void ResetZoom() => Zoom = 1.0;

    [RelayCommand]
    private async Task DownloadAsync()
    {
        Status = "Downloading original...";
        await Task.Delay(200); // placeholder until real download wired
        Status = "Downloaded to cache.";
    }

    [RelayCommand]
    private void Back()
    {
        if (_previous is not null)
        {
            _navigation.Navigate(_previous);
        }
    }
}
