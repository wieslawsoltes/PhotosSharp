namespace PhotosSharp.Avalonia.Services;

public interface IConnectivityService
{
    bool IsOnline { get; }
    event EventHandler<bool>? OnlineChanged;
    void GoOnline();
    void GoOffline();
    void SetOnline(bool online);
}

public sealed class ConnectivityService : IConnectivityService
{
    private bool _isOnline = true;
    public bool IsOnline => _isOnline;
    public event EventHandler<bool>? OnlineChanged;

    public void GoOnline() => SetOnline(true);
    public void GoOffline() => SetOnline(false);

    public void SetOnline(bool online)
    {
        if (_isOnline == online) return;
        _isOnline = online;
        OnlineChanged?.Invoke(this, _isOnline);
    }
}
