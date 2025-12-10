namespace PhotosSharp.Core.Auth;

public static class AuthEndpoints
{
    public const string SignIn = "https://idmsa.apple.com/appleauth/auth/signin";
    public const string VerifyTrustedDevice = "https://idmsa.apple.com/appleauth/auth/verify/trusteddevice";
    public const string TrustDevice = "https://idmsa.apple.com/appleauth/auth/2sv/trust";
    public const string SetupLogin = "https://setup.icloud.com/setup/ws/1/login";
}
