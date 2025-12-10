using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Avalonia.Services;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly INavigationService _navigation;
    private readonly SettingsViewModel _settings;
    public INavigationService Navigation => _navigation;

    [ObservableProperty]
    private string _title = "PhotosSharp";

    public MainViewModel(INavigationService navigation, SignInViewModel signIn, SettingsViewModel settings)
    {
        _navigation = navigation;
        _settings = settings;
        _navigation.Navigate(signIn);
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _navigation.Navigate(_settings);
    }
}
