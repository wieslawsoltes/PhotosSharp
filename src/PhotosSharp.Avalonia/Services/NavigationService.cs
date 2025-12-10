using CommunityToolkit.Mvvm.ComponentModel;
using PhotosSharp.Avalonia.ViewModels;

namespace PhotosSharp.Avalonia.Services;

public interface INavigationService
{
    ViewModelBase? CurrentViewModel { get; }
    void Navigate(ViewModelBase viewModel);
}

public sealed partial class NavigationService : ObservableObject, INavigationService
{
    [ObservableProperty]
    private ViewModelBase? _currentViewModel;

    public void Navigate(ViewModelBase viewModel)
    {
        CurrentViewModel = viewModel;
    }
}
