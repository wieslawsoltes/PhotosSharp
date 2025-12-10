using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Http;
using PhotosSharp.Core.Photos;

namespace PhotosSharp.Core.Tests.Photos;

public class ApplePhotosServiceTests
{
    [Fact]
    public async Task GetAlbums_PaginatesAndMaps()
    {
        var fixtures = new[]
        {
            new FixtureResponse(HttpStatusCode.OK, """
            {
              "nextCursor": "cursor-2",
              "syncToken": "token-1",
              "albums": [
                { "id": "A1", "name": "Recents", "assetCount": 2, "type": "smart", "created": "2024-01-01T00:00:00Z", "modified": "2024-01-02T00:00:00Z" }
              ]
            }
            """),
            new FixtureResponse(HttpStatusCode.OK, """
            {
              "nextCursor": null,
              "syncToken": "token-2",
              "albums": [
                { "id": "A2", "name": "Favorites", "assetCount": 1, "type": "smart", "created": "2024-01-03T00:00:00Z", "modified": "2024-01-04T00:00:00Z" }
              ]
            }
            """)
        };

        var handler = new StubSequenceHandler(fixtures);
        var factory = new TestHttpClientFactory(handler);
        var service = new ApplePhotosService(factory, NullLogger<ApplePhotosService>.Instance);
        var session = FakeSession();

        var page1 = await service.GetAlbumsAsync(session, new PagingOptions(Limit: 1), CancellationToken.None);
        Assert.Equal("cursor-2", page1.NextCursor);
        Assert.Equal("token-1", page1.SyncToken);
        Assert.Single(page1.Items);
        Assert.Equal("Recents", page1.Items[0].Name);

        handler.AssertLastRequestPath("/co/albums");
        handler.AssertLastQueryContains("limit=1");

        var page2 = await service.GetAlbumsAsync(session, new PagingOptions(Cursor: page1.NextCursor), CancellationToken.None);
        Assert.Null(page2.NextCursor);
        Assert.Equal("token-2", page2.SyncToken);
        Assert.Single(page2.Items);
        Assert.Equal("A2", page2.Items[0].Id);

        handler.AssertLastQueryContains("cursor=cursor-2");
    }

    [Fact]
    public async Task GetAssets_MapsResourcesAndSyncToken()
    {
        var fixture = new FixtureResponse(HttpStatusCode.OK, """
        {
          "nextCursor": null,
          "syncToken": "sync-123",
          "assets": [
            {
              "id": "P1",
              "mediaType": "image",
              "filename": "IMG_0001.JPG",
              "created": "2024-01-01T00:00:00Z",
              "modified": "2024-01-02T00:00:00Z",
              "width": 4000,
              "height": 3000,
              "albumIds": ["A1"],
              "resources": [
                { "id": "R1", "type": "original", "url": "https://example.com/original.jpg", "size": 1024, "width": 4000, "height": 3000, "checksum": "abc", "checksumAlgorithm": "sha1" }
              ]
            }
          ]
        }
        """);

        var handler = new StubSequenceHandler(new[] { fixture });
        var factory = new TestHttpClientFactory(handler);
        var service = new ApplePhotosService(factory, NullLogger<ApplePhotosService>.Instance);
        var session = FakeSession();

        var page = await service.GetAssetsAsync(session, new PagingOptions(SyncToken: "prev-token"), CancellationToken.None);

        Assert.Null(page.NextCursor);
        Assert.Equal("sync-123", page.SyncToken);
        Assert.Single(page.Items);
        var asset = page.Items[0];
        Assert.Equal(AssetType.Image, asset.Type);
        Assert.Equal("IMG_0001.JPG", asset.Filename);
        Assert.Single(asset.Resources);
        Assert.Equal("abc", asset.Resources[0].Checksum);

        handler.AssertLastQueryContains("syncToken=prev-token");
    }

    private static AuthSession FakeSession()
    {
        var cookies = new CookieContainer();
        cookies.Add(new Cookie("X_APPLE_WEB_KB", "kb", "/", ".icloud.com"));
        return new AuthSession("user@icloud.com", "123", cookies, DateTimeOffset.UtcNow.AddHours(1), "trust", new Uri("https://p01-photosws.icloud.com/"));
    }

    private sealed record FixtureResponse(HttpStatusCode StatusCode, string Body, string ContentType = "application/json");

    private sealed class StubSequenceHandler : HttpMessageHandler
    {
        private readonly Queue<FixtureResponse> _responses;
        private HttpRequestMessage? _lastRequest;

        public StubSequenceHandler(IEnumerable<FixtureResponse> responses)
        {
            _responses = new Queue<FixtureResponse>(responses);
        }

        public void AssertLastRequestPath(string path)
        {
            Assert.NotNull(_lastRequest);
            Assert.Equal(path, _lastRequest!.RequestUri!.AbsolutePath);
        }

        public void AssertLastQueryContains(string fragment)
        {
            Assert.NotNull(_lastRequest);
            Assert.Contains(fragment, _lastRequest!.RequestUri!.Query);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _lastRequest = request;

            if (_responses.Count == 0)
            {
                throw new InvalidOperationException("No responses configured.");
            }

            var next = _responses.Dequeue();

            var response = new HttpResponseMessage(next.StatusCode)
            {
                Content = new StringContent(next.Body, Encoding.UTF8, next.ContentType)
            };

            return Task.FromResult(response);
        }
    }

    private sealed class TestHttpClientFactory : IAppleHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public TestHttpClientFactory(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient Create(CookieContainer cookieContainer)
        {
            return new HttpClient(_handler, disposeHandler: false);
        }
    }
}
