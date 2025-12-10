using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PhotosSharp.Core.Http;
using PhotosSharp.Core.Logging;

namespace PhotosSharp.Core.Auth;

/// <summary>
/// Handles Apple ID authentication against the iCloud web endpoints.
/// </summary>
public sealed class AppleAuthService : IAuthService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IAppleHttpClientFactory _clientFactory;
    private readonly ICredentialStore _credentialStore;
    private readonly ILogger<AppleAuthService> _logger;

    public AppleAuthService(IAppleHttpClientFactory clientFactory, ICredentialStore credentialStore, ILogger<AppleAuthService> logger)
    {
        _clientFactory = clientFactory;
        _credentialStore = credentialStore;
        _logger = logger;
    }

    public async Task<AuthResult> SignInAsync(AuthCredentials credentials, AuthOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        var correlationId = Logging.LogContext.NewCorrelationId();
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, correlationId, credentials.AppleId);
        _logger.LogInformation("Starting sign-in for Apple ID.");

        var cookies = new CookieContainer();
        using var client = _clientFactory.Create(cookies);

        using var request = new HttpRequestMessage(HttpMethod.Post, AuthEndpoints.SignIn)
        {
            Content = JsonContent.Create(new
            {
                accountName = credentials.AppleId,
                password = credentials.Password,
                rememberMe = false
            })
        };

        AddDefaultHeaders(request);

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var scnt = response.Headers.TryGetValues("scnt", out var scntValues) ? scntValues.FirstOrDefault() : null;
            var sessionId = response.Headers.TryGetValues("X-Apple-ID-Session-Id", out var sessionValues) ? sessionValues.FirstOrDefault() : null;

            if (string.IsNullOrWhiteSpace(scnt) || string.IsNullOrWhiteSpace(sessionId))
            {
                throw new InvalidOperationException("Two-factor was requested but challenge headers were missing.");
            }

            _logger.LogInformation("Two-factor authentication required.");
            return AuthResult.RequireTwoFactor(new TwoFactorChallenge(credentials.AppleId, scnt!, sessionId!));
        }

        response.EnsureSuccessStatusCode();

        var session = await BootstrapAsync(credentials.AppleId, cookies, client, cancellationToken).ConfigureAwait(false);
        await _credentialStore.SaveAsync(credentials.AppleId, session.ToSnapshot(), cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Authentication completed for {AccountId}.", session.AccountId);
        return AuthResult.Success(session);
    }

    public async Task<AuthSession> SubmitTwoFactorCodeAsync(TwoFactorChallenge challenge, string verificationCode, AuthOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentException.ThrowIfNullOrWhiteSpace(verificationCode);
        var correlationId = Logging.LogContext.NewCorrelationId();
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, correlationId, challenge.AppleId);
        _logger.LogInformation("Submitting two-factor code for Apple ID.");

        var cookies = new CookieContainer();
        using var client = _clientFactory.Create(cookies);

        using var verifyRequest = new HttpRequestMessage(HttpMethod.Post, AuthEndpoints.VerifyTrustedDevice)
        {
            Content = JsonContent.Create(new
            {
                securityCode = new { code = verificationCode }
            })
        };

        AddDefaultHeaders(verifyRequest);
        AddChallengeHeaders(verifyRequest, challenge);

        using var verifyResponse = await client.SendAsync(verifyRequest, cancellationToken).ConfigureAwait(false);
        verifyResponse.EnsureSuccessStatusCode();

        if (options.TrustThisDevice)
        {
            using var trustRequest = new HttpRequestMessage(HttpMethod.Post, AuthEndpoints.TrustDevice);
            AddDefaultHeaders(trustRequest);
            AddChallengeHeaders(trustRequest, challenge);

            using var trustResponse = await client.SendAsync(trustRequest, cancellationToken).ConfigureAwait(false);
            trustResponse.EnsureSuccessStatusCode();
        }

        var session = await BootstrapAsync(challenge.AppleId, cookies, client, cancellationToken).ConfigureAwait(false);
        await _credentialStore.SaveAsync(challenge.AppleId, session.ToSnapshot(), cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Two-factor authentication completed for {AccountId}.", session.AccountId);
        return session;
    }

    private static void AddDefaultHeaders(HttpRequestMessage request)
    {
        request.Headers.Referrer = new Uri("https://www.icloud.com/");
        request.Headers.TryAddWithoutValidation("Origin", "https://www.icloud.com");
    }

    private static void AddChallengeHeaders(HttpRequestMessage request, TwoFactorChallenge challenge)
    {
        request.Headers.TryAddWithoutValidation("scnt", challenge.Scnt);
        request.Headers.TryAddWithoutValidation("X-Apple-ID-Session-Id", challenge.SessionId);
    }

    private async Task<AuthSession> BootstrapAsync(string accountId, CookieContainer cookies, HttpClient client, CancellationToken cancellationToken)
    {
        using var setupRequest = new HttpRequestMessage(HttpMethod.Post, AuthEndpoints.SetupLogin)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };

        AddDefaultHeaders(setupRequest);

        using var setupResponse = await client.SendAsync(setupRequest, cancellationToken).ConfigureAwait(false);
        setupResponse.EnsureSuccessStatusCode();

        await using var contentStream = await setupResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var setup = await JsonSerializer.DeserializeAsync<SetupLoginResponse>(contentStream, SerializerOptions, cancellationToken).ConfigureAwait(false);

        if (setup?.DsInfo?.Dsid is null)
        {
            throw new InvalidOperationException("Login succeeded but DSID was missing from setup response.");
        }

        var expiresAt = ResolveExpiry(cookies);
        var trustToken = ExtractTrustToken(cookies);
        var webServicesUrl = setup.Webservices?.Photos?.Url is { } url && Uri.TryCreate(url, UriKind.Absolute, out var photosUrl) ? photosUrl : null;

        return new AuthSession(accountId, setup.DsInfo.Dsid, cookies, expiresAt, trustToken, webServicesUrl);
    }

    private static string? ExtractTrustToken(CookieContainer container)
    {
        var cookies = container.GetAllCookies();
        foreach (Cookie cookie in cookies)
        {
            if (cookie.Name.Equals("X-APPLE-WEBAUTH-TOKEN", StringComparison.OrdinalIgnoreCase))
            {
                return cookie.Value;
            }
        }

        return null;
    }

    private static DateTimeOffset ResolveExpiry(CookieContainer container)
    {
        var cookies = container.GetAllCookies();
        var max = cookies.Cast<Cookie>().Where(c => c.Expires != DateTime.MinValue).Select(c => (DateTimeOffset?)c.Expires).Max();
        return max ?? DateTimeOffset.UtcNow.AddHours(8);
    }

    private sealed record SetupLoginResponse(DsInfo DsInfo, Webservices? Webservices);

    private sealed record DsInfo(string Dsid);

    private sealed record Webservices(WebserviceNode? Photos);

    private sealed record WebserviceNode(string? Url);
}
