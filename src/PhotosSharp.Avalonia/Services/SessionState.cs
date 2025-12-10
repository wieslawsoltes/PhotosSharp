using PhotosSharp.Core.Auth;

namespace PhotosSharp.Avalonia.Services;

public interface ISessionState
{
    AuthSession? CurrentSession { get; }
    void SetSession(AuthSession session);
    void Clear();
    event EventHandler? SessionExpired;
    void NotifyExpired();
}

public sealed class SessionState : ISessionState
{
    public AuthSession? CurrentSession { get; private set; }
    public event EventHandler? SessionExpired;

    public void SetSession(AuthSession session)
    {
        CurrentSession = session;
    }

    public void Clear()
    {
        CurrentSession = null;
        SessionExpired?.Invoke(this, EventArgs.Empty);
    }

    public void NotifyExpired()
    {
        Clear();
    }
}
