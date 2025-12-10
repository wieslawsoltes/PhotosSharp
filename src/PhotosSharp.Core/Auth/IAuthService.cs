namespace PhotosSharp.Core.Auth;

public interface IAuthService
{
    /// <summary>
    /// Attempts to sign in with Apple ID credentials. May require a subsequent two-factor step.
    /// </summary>
    Task<AuthResult> SignInAsync(AuthCredentials credentials, AuthOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Completes two-factor authentication and optionally trusts the device.
    /// </summary>
    Task<AuthSession> SubmitTwoFactorCodeAsync(TwoFactorChallenge challenge, string verificationCode, AuthOptions options, CancellationToken cancellationToken = default);
}
