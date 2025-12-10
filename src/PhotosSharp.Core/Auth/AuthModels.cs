using System.Net;

namespace PhotosSharp.Core.Auth;

/// <summary>
/// User supplied credentials for Apple ID authentication.
/// </summary>
public sealed record AuthCredentials(string AppleId, string Password);

/// <summary>
/// Options that adjust the authentication workflow.
/// </summary>
public sealed record AuthOptions(bool TrustThisDevice = true);

/// <summary>
/// Represents an authenticated session and related tokens.
/// </summary>
public sealed record AuthSession(
    string AccountId,
    string DsId,
    CookieContainer Cookies,
    DateTimeOffset ExpiresAt,
    string? TrustToken = null,
    Uri? WebServicesUrl = null)
{
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}

/// <summary>
/// Returned when 2FA is required to complete sign-in.
/// </summary>
public sealed record TwoFactorChallenge(string AppleId, string Scnt, string SessionId);

/// <summary>
/// Result of a sign-in attempt.
/// </summary>
public sealed record AuthResult(AuthResultStatus Status, AuthSession? Session, TwoFactorChallenge? Challenge)
{
    public static AuthResult Success(AuthSession session) => new(AuthResultStatus.Authenticated, session, null);
    public static AuthResult RequireTwoFactor(TwoFactorChallenge challenge) => new(AuthResultStatus.TwoFactorRequired, null, challenge);
}

public enum AuthResultStatus
{
    Authenticated = 0,
    TwoFactorRequired = 1
}
