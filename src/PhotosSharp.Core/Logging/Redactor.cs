using System.Net.Http.Headers;

namespace PhotosSharp.Core.Logging;

public static class Redactor
{
    private static readonly string[] SensitiveHeaders = { "Authorization", "Cookie", "Set-Cookie", "X-Apple-ID-Session-Id", "scnt" };

    public static IDictionary<string, string> SanitizeHeaders(HttpRequestMessage request)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers)
        {
            result[header.Key] = SensitiveHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase)
                ? "***"
                : string.Join(",", header.Value);
        }

        if (request.Content?.Headers is HttpContentHeaders contentHeaders)
        {
            foreach (var header in contentHeaders)
            {
                result[header.Key] = SensitiveHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase)
                    ? "***"
                    : string.Join(",", header.Value);
            }
        }

        return result;
    }
}
