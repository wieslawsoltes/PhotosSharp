using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Core.Photos;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class AlbumItemViewModel : ObservableObject
{
    [ObservableProperty] private string _id = string.Empty;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private int _count;
    [ObservableProperty] private IBrush _background = Brushes.DimGray;
    [ObservableProperty] private IRelayCommand? _openCommand;

    public static AlbumItemViewModel FromAlbum(Album album)
    {
        return new AlbumItemViewModel
        {
            Id = album.Id,
            Name = album.Name,
            Count = album.AssetCount ?? 0,
            Background = PickColor(album.Id)
        };
    }

    public static IBrush PickColor(string id)
    {
        // Deterministic pastel based on id hash to differentiate tiles.
        var hash = id.GetHashCode();
        var r = (byte)(128 + (hash & 0x7F));
        var g = (byte)(128 + ((hash >> 8) & 0x7F));
        var b = (byte)(128 + ((hash >> 16) & 0x7F));
        return new SolidColorBrush(Color.FromArgb(255, r, g, b));
    }
}
