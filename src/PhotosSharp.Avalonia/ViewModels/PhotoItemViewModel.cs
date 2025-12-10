using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class PhotoItemViewModel : ObservableObject
{
    [ObservableProperty] private string _id = string.Empty;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private bool _isCached;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private string _status = "Remote";
    [ObservableProperty] private IBrush _background = Brushes.DimGray;
    [ObservableProperty] private IRelayCommand? _openCommand;

    public async Task SimulateLazyLoadAsync(CancellationToken cancellationToken)
    {
        if (IsCached || IsDownloading)
        {
            return;
        }

        IsDownloading = true;
        Status = "Downloading";
        await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        IsDownloading = false;
        IsCached = true;
        Status = "Cached";
    }

    public static PhotoItemViewModel FromAsset(string id, string name, string seed)
    {
        return new PhotoItemViewModel
        {
            Id = id,
            Name = name,
            Background = AlbumItemViewModel.PickColor(seed),
            Status = "Remote"
        };
    }
}
