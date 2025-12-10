using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace PhotosSharp.Core.Http;

public interface IAppleHttpClientFactory
{
    HttpClient Create(CookieContainer cookieContainer);
}

/// <summary>
/// Provides HttpClient instances configured for the Apple web APIs with shared cookie management.
/// </summary>
public sealed class AppleHttpClientFactory : IAppleHttpClientFactory
{
    private readonly TimeSpan _timeout;
    private readonly string _userAgent;

    public AppleHttpClientFactory(TimeSpan? timeout = null, string? userAgent = null)
    {
        _timeout = timeout ?? TimeSpan.FromSeconds(100);
        _userAgent = userAgent ?? "PhotosSharp/0.1 (+https://github.com/PhotosSharp)";
    }

    public HttpClient Create(CookieContainer cookieContainer)
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = cookieContainer,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip
        };

        var client = new HttpClient(handler)
        {
            Timeout = _timeout
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd(_userAgent);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");

        return client;
    }
}
