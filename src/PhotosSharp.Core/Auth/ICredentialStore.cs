using System.Net;
using PhotosSharp.Core.Http;

namespace PhotosSharp.Core.Auth;

/// <summary>
/// Persists session material such as cookies and trust tokens.
/// Implementations should encrypt data at rest where supported.
/// </summary>
public interface ICredentialStore
{
    Task SaveAsync(string accountId, AuthSessionSnapshot snapshot, CancellationToken cancellationToken);

    Task<AuthSessionSnapshot?> LoadAsync(string accountId, CancellationToken cancellationToken);

    Task RemoveAsync(string accountId, CancellationToken cancellationToken);
}

/// <summary>
/// Snapshot of session data suitable for persistence.
/// </summary>
public sealed record AuthSessionSnapshot(
    string AccountId,
    string DsId,
    IReadOnlyList<PersistedCookie> Cookies,
    DateTimeOffset ExpiresAt,
    string? TrustToken,
    Uri? WebServicesUrl);

public sealed record PersistedCookie(
    string Name,
    string Value,
    string Domain,
    string Path,
    DateTimeOffset? Expires,
    bool Secure,
    bool HttpOnly);

public static class CredentialStoreExtensions
{
    public static AuthSession ToAuthSession(this AuthSessionSnapshot snapshot)
    {
        var container = new CookieContainer();
        foreach (var cookie in snapshot.Cookies)
        {
            var c = new Cookie(cookie.Name, cookie.Value, cookie.Path, cookie.Domain)
            {
                HttpOnly = cookie.HttpOnly,
                Secure = cookie.Secure
            };

            if (cookie.Expires.HasValue)
            {
                c.Expires = cookie.Expires.Value.UtcDateTime;
            }

            container.Add(c);
        }

        return new AuthSession(snapshot.AccountId, snapshot.DsId, container, snapshot.ExpiresAt, snapshot.TrustToken, snapshot.WebServicesUrl);
    }

    public static AuthSessionSnapshot ToSnapshot(this AuthSession session)
    {
        var cookies = new List<PersistedCookie>();
        var allCookies = session.Cookies.GetAllCookies();

        foreach (Cookie cookie in allCookies)
        {
            DateTimeOffset? expires = null;

            if (!cookie.Expired && cookie.Expires != DateTime.MinValue && cookie.Expires != DateTime.MaxValue)
            {
                expires = cookie.Expires;
            }

            cookies.Add(new PersistedCookie(
                cookie.Name,
                cookie.Value,
                cookie.Domain,
                cookie.Path,
                expires,
                cookie.Secure,
                cookie.HttpOnly));
        }

        return new AuthSessionSnapshot(session.AccountId, session.DsId, cookies, session.ExpiresAt, session.TrustToken, session.WebServicesUrl);
    }
}
