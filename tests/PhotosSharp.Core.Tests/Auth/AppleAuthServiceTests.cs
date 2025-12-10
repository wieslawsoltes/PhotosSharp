using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Http;

namespace PhotosSharp.Core.Tests.Auth;

public class AppleAuthServiceTests
{
    [Fact]
    public async Task SignIn_WhenNoTwoFactor_ReturnsSessionAndPersists()
    {
        var setupResponse = """
        {
          "dsInfo": { "dsid": "1234567890" },
          "webservices": {
            "photos": { "url": "https://p01-photosws.icloud.com" }
          }
        }
        """;

        var testFactory = new TestHttpClientFactory((_, cookieContainer) => new StubHttpMessageHandler(cookieContainer, new[]
        {
            (ResponseFactory)((request, cookies) =>
            {
                Assert.Equal(AuthEndpoints.SignIn, request.RequestUri!.ToString());
                cookies.Add(new Cookie("X_APPLE_WEB_KB", "kb123", "/", ".icloud.com"));
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
            (ResponseFactory)((request, _) =>
            {
                Assert.Equal(AuthEndpoints.SetupLogin, request.RequestUri!.ToString());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(setupResponse, Encoding.UTF8, "application/json")
                };
            })
        }));

        var store = new InMemoryCredentialStore();
        var service = new AppleAuthService(testFactory, store, NullLogger<AppleAuthService>.Instance);

        var result = await service.SignInAsync(new AuthCredentials("user@icloud.com", "password"), new AuthOptions(), CancellationToken.None);

        Assert.Equal(AuthResultStatus.Authenticated, result.Status);
        Assert.NotNull(result.Session);
        Assert.Equal("1234567890", result.Session!.DsId);
        Assert.False(result.Session.IsExpired(DateTimeOffset.UtcNow));

        var persisted = await store.LoadAsync("user@icloud.com", CancellationToken.None);
        Assert.NotNull(persisted);
        Assert.Equal("1234567890", persisted!.DsId);
    }

    [Fact]
    public async Task SignIn_WhenTwoFactorRequired_CompletesAfterCode()
    {
        var setupResponse = """
        {
          "dsInfo": { "dsid": "246813579" },
          "webservices": {
            "photos": { "url": "https://p01-photosws.icloud.com" }
          }
        }
        """;

        var testFactory = new TestHttpClientFactory((callIndex, cookieContainer) =>
        {
            return callIndex switch
            {
                1 => new StubHttpMessageHandler(cookieContainer, new[]
                {
                    (ResponseFactory)((request, _) =>
                    {
                        Assert.Equal(AuthEndpoints.SignIn, request.RequestUri!.ToString());
                        var response = new HttpResponseMessage(HttpStatusCode.Conflict);
                        response.Headers.Add("scnt", "scnt-token");
                        response.Headers.Add("X-Apple-ID-Session-Id", "session-token");
                        return response;
                    })
                }),
                _ => new StubHttpMessageHandler(cookieContainer, new[]
                {
                    (ResponseFactory)((request, cookies) =>
                    {
                        Assert.Equal(AuthEndpoints.VerifyTrustedDevice, request.RequestUri!.ToString());
                        cookies.Add(new Cookie("X_APPLE_WEB_KB", "kb123", "/", ".icloud.com"));
                        return new HttpResponseMessage(HttpStatusCode.NoContent);
                    }),
                    (ResponseFactory)((request, cookies) =>
                    {
                        Assert.Equal(AuthEndpoints.TrustDevice, request.RequestUri!.ToString());
                        cookies.Add(new Cookie("X-APPLE-WEBAUTH-TOKEN", "trust123", "/", ".icloud.com"));
                        return new HttpResponseMessage(HttpStatusCode.NoContent);
                    }),
                    (ResponseFactory)((request, _) =>
                    {
                        Assert.Equal(AuthEndpoints.SetupLogin, request.RequestUri!.ToString());
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent(setupResponse, Encoding.UTF8, "application/json")
                        };
                    })
                })
            };
        });

        var store = new InMemoryCredentialStore();
        var service = new AppleAuthService(testFactory, store, NullLogger<AppleAuthService>.Instance);

        var result = await service.SignInAsync(new AuthCredentials("user@icloud.com", "password"), new AuthOptions(), CancellationToken.None);
        Assert.Equal(AuthResultStatus.TwoFactorRequired, result.Status);
        Assert.NotNull(result.Challenge);
        Assert.Equal("scnt-token", result.Challenge!.Scnt);

        var session = await service.SubmitTwoFactorCodeAsync(result.Challenge!, "123456", new AuthOptions(), CancellationToken.None);

        Assert.Equal("246813579", session.DsId);
        Assert.Equal("trust123", session.TrustToken);
        Assert.False(session.IsExpired(DateTimeOffset.UtcNow));

        var persisted = await store.LoadAsync("user@icloud.com", CancellationToken.None);
        Assert.NotNull(persisted);
        Assert.Equal("trust123", persisted!.TrustToken);
    }

    private delegate HttpResponseMessage ResponseFactory(HttpRequestMessage request, CookieContainer cookies);

    private sealed class TestHttpClientFactory : IAppleHttpClientFactory
    {
        private readonly Func<int, CookieContainer, HttpMessageHandler> _handlerFactory;
        private int _callCount;

        public TestHttpClientFactory(Func<int, CookieContainer, HttpMessageHandler> handlerFactory)
        {
            _handlerFactory = handlerFactory;
        }

        public HttpClient Create(CookieContainer cookieContainer)
        {
            var callIndex = Interlocked.Increment(ref _callCount);
            var handler = _handlerFactory(callIndex, cookieContainer);
            return new HttpClient(handler);
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<ResponseFactory> _responses;
        private readonly CookieContainer _cookies;

        public StubHttpMessageHandler(CookieContainer cookies, IEnumerable<ResponseFactory> responses)
        {
            _responses = new Queue<ResponseFactory>(responses);
            _cookies = cookies;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException($"No response configured for {request.Method} {request.RequestUri}.");
            }

            var responseFactory = _responses.Dequeue();
            var response = responseFactory(request, _cookies);
            return Task.FromResult(response);
        }
    }
}
