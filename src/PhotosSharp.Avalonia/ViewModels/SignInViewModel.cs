using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhotosSharp.Avalonia.Services;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Photos;

namespace PhotosSharp.Avalonia.ViewModels;

public sealed partial class SignInViewModel : ViewModelBase
{
    private readonly IAuthService _authService;
    private readonly INavigationService _navigation;
    private readonly ISessionState _sessionState;
    private readonly Func<AlbumsViewModel> _albumsFactory;
    private TwoFactorChallenge? _pendingChallenge;

    [ObservableProperty]
    private string _appleId = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _status = "Sign in with your Apple ID to load iCloud Photos.";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isTwoFactorRequired;

    [ObservableProperty]
    private string _twoFactorCode = string.Empty;

    [ObservableProperty]
    private bool _trustThisDevice = true;

    public SignInViewModel(IAuthService authService, INavigationService navigation, ISessionState sessionState, Func<AlbumsViewModel> albumsFactory)
    {
        _authService = authService;
        _navigation = navigation;
        _sessionState = sessionState;
        _albumsFactory = albumsFactory;
        _sessionState.SessionExpired += (_, _) =>
        {
            Status = "Session expired. Please sign in again.";
            _navigation.Navigate(this);
        };
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(AppleId) || string.IsNullOrWhiteSpace(Password))
        {
            Status = "Enter Apple ID and password.";
            return;
        }

        try
        {
            IsBusy = true;
            Status = "Signing in...";

            var result = await _authService.SignInAsync(new AuthCredentials(AppleId.Trim(), Password), new AuthOptions(TrustThisDevice), CancellationToken.None).ConfigureAwait(false);

            if (result.Status == AuthResultStatus.TwoFactorRequired)
            {
                _pendingChallenge = result.Challenge;
                IsTwoFactorRequired = true;
                TwoFactorCode = string.Empty;
                Status = "Enter the verification code sent to your trusted device.";
                return;
            }

            if (result.Session is not null)
            {
                Status = "Signed in.";
                _sessionState.SetSession(result.Session);
                _navigation.Navigate(_albumsFactory());
                Password = string.Empty;
            }
            else
            {
                Status = "Sign-in did not return a session.";
            }
        }
        catch (Exception ex)
        {
            Status = $"Failed to sign in: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SubmitTwoFactorAsync()
    {
        if (IsBusy || _pendingChallenge is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(TwoFactorCode))
        {
            Status = "Enter the verification code.";
            return;
        }

        try
        {
            IsBusy = true;
            Status = "Verifying code...";

            var session = await _authService.SubmitTwoFactorCodeAsync(_pendingChallenge, TwoFactorCode.Trim(), new AuthOptions(TrustThisDevice), CancellationToken.None).ConfigureAwait(false);
            Status = "Signed in.";
            IsTwoFactorRequired = false;
            TwoFactorCode = string.Empty;
            Password = string.Empty;
            _pendingChallenge = null;

            _sessionState.SetSession(session);
            _navigation.Navigate(_albumsFactory());
        }
        catch (Exception ex)
        {
            Status = $"Failed to verify code: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
