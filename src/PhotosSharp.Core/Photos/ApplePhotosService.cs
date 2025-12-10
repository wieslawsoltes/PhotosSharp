using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Http;
using PhotosSharp.Core.Logging;
using System.Linq;

namespace PhotosSharp.Core.Photos;

/// <summary>
/// Photos API client that wraps the iCloud Photos web endpoints.
/// </summary>
public sealed class ApplePhotosService : IPhotosService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IAppleHttpClientFactory _clientFactory;
    private readonly ILogger<ApplePhotosService> _logger;
    private readonly PhotosServiceOptions _options;

    public ApplePhotosService(IAppleHttpClientFactory clientFactory, ILogger<ApplePhotosService> logger, PhotosServiceOptions? options = null)
    {
        _clientFactory = clientFactory;
        _logger = logger;
        _options = options ?? new PhotosServiceOptions();
    }

    public Task<SyncPage<Album>> GetAlbumsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default)
    {
        var uri = BuildUri(session, "albums", options);
        return GetPagedAsync<AlbumResponse, Album>(session, uri, MapAlbums, cancellationToken);
    }

    public Task<SyncPage<Asset>> GetAssetsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default)
    {
        var uri = BuildUri(session, "assets", options);
        return GetPagedAsync<AssetResponse, Asset>(session, uri, MapAssets, cancellationToken);
    }

    public Task<SyncPage<Asset>> GetAlbumAssetsAsync(AuthSession session, string albumId, PagingOptions? options = null, CancellationToken cancellationToken = default)
    {
        var uri = BuildUri(session, $"albums/{Uri.EscapeDataString(albumId)}/assets", options);
        return GetPagedAsync<AssetResponse, Asset>(session, uri, MapAssets, cancellationToken);
    }

    public async Task<Asset?> GetAssetDetailsAsync(AuthSession session, string assetId, CancellationToken cancellationToken = default)
    {
        var uri = BuildUri(session, $"assets/{Uri.EscapeDataString(assetId)}", null);
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, Logging.LogContext.NewCorrelationId(), session.AccountId);
        using var response = await SendAsync(session, () => new HttpRequestMessage(HttpMethod.Get, uri), cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var dto = await JsonSerializer.DeserializeAsync<AssetDto>(content, SerializerOptions, cancellationToken).ConfigureAwait(false);
        if (dto is null)
        {
            return null;
        }

        return MapAsset(dto);
    }

    private async Task<SyncPage<TModel>> GetPagedAsync<TResponse, TModel>(
        AuthSession session,
        Uri uri,
        Func<TResponse, IReadOnlyList<TModel>> map,
        CancellationToken cancellationToken)
        where TResponse : class
    {
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, Logging.LogContext.NewCorrelationId(), session.AccountId);
        using var response = await SendAsync(session, () => new HttpRequestMessage(HttpMethod.Get, uri), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var dto = await JsonSerializer.DeserializeAsync<TResponse>(content, SerializerOptions, cancellationToken).ConfigureAwait(false);

        if (dto is null)
        {
            return new SyncPage<TModel>(Array.Empty<TModel>(), null, null);
        }

        var items = map(dto);
        var nextCursor = dto switch
        {
            AlbumResponse a => a.NextCursor,
            AssetResponse a => a.NextCursor,
            _ => null
        };

        var syncToken = dto switch
        {
            AlbumResponse a => a.SyncToken,
            AssetResponse a => a.SyncToken,
            _ => null
        };

        return new SyncPage<TModel>(items, nextCursor, syncToken);
    }

    private async Task<HttpResponseMessage> SendAsync(AuthSession session, Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
    {
        var cookies = session.Cookies;
        using var client = _clientFactory.Create(cookies);

        var attempt = 0;
        var delay = _options.InitialRetryDelay;

        while (true)
        {
            attempt++;

            using var request = createRequest();
            request.Headers.Referrer = session.WebServicesUrl ?? new Uri("https://www.icloud.com/");

            var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            if (ShouldRetry(response.StatusCode) && attempt < _options.MaxRetries)
            {
                var safeHeaders = Logging.Redactor.SanitizeHeaders(request);
                _logger.LogWarning("Transient status {StatusCode} for {Method} {Uri}. Retrying attempt {Attempt}/{MaxRetries}. Headers: {@Headers}", response.StatusCode, request.Method, request.RequestUri, attempt, _options.MaxRetries, safeHeaders);
                response.Dispose();
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, _options.MaxRetryDelay.TotalMilliseconds));
                continue;
            }

            var headers = Logging.Redactor.SanitizeHeaders(request);
            _logger.LogError("Photos API returned {StatusCode} for {Method} {Uri}. Headers: {@Headers}", response.StatusCode, request.Method, request.RequestUri, headers);
            await ThrowForStatus(response).ConfigureAwait(false);
        }
    }

    private static bool ShouldRetry(HttpStatusCode statusCode)
    {
        var numeric = (int)statusCode;
        if (statusCode == HttpStatusCode.TooManyRequests)
        {
            return true;
        }

        return numeric >= 500 && numeric <= 599;
    }

    private static Task ThrowForStatus(HttpResponseMessage response)
    {
        var status = response.StatusCode;

        response.Dispose();

        throw status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new UnauthorizedAccessException($"Photos API returned {status}."),
            _ => new HttpRequestException($"Photos API returned {status}.", null, status)
        };
    }

    private IReadOnlyList<Album> MapAlbums(AlbumResponse response)
    {
        if (response.Albums is null || response.Albums.Count == 0)
        {
            return Array.Empty<Album>();
        }

        return response.Albums
            .Select(a => new Album(a.Id, a.Name, a.AssetCount, a.Type, a.CoverAssetId, a.Created, a.Modified))
            .ToArray();
    }

    private IReadOnlyList<Asset> MapAssets(AssetResponse response)
    {
        if (response.Assets is null || response.Assets.Count == 0)
        {
            return Array.Empty<Asset>();
        }

        return response.Assets.Select(MapAsset).ToArray();
    }

    private static Asset MapAsset(AssetDto dto)
    {
        var resources = dto.Resources?.Select(MapResource).Where(r => r is not null).ToArray() ?? Array.Empty<MediaResource>();
        return new Asset(
            dto.Id,
            ParseAssetType(dto.MediaType),
            dto.Filename,
            dto.Created,
            dto.Modified,
            dto.Width,
            dto.Height,
            resources,
            dto.AlbumIds);
    }

    private static MediaResource MapResource(MediaResourceDto dto)
    {
        var uri = Uri.TryCreate(dto.Url, UriKind.Absolute, out var parsed)
            ? parsed
            : new Uri("about:blank");

        return new MediaResource(dto.Id, dto.ResourceType, uri, dto.Size, dto.Width, dto.Height, dto.Checksum, dto.ChecksumAlgorithm);
    }

    private Uri BuildUri(AuthSession session, string relativePath, PagingOptions? options)
    {
        if (session.WebServicesUrl is null)
        {
            throw new InvalidOperationException("WebServicesUrl was not provided in the session.");
        }

        var baseUri = session.WebServicesUrl;
        var builder = new UriBuilder(new Uri(baseUri, $"co/{relativePath}"));

        var query = new List<string>();
        if (options?.Limit is { } limit)
        {
            query.Add($"limit={limit}");
        }

        if (!string.IsNullOrWhiteSpace(options?.Cursor))
        {
            query.Add($"cursor={Uri.EscapeDataString(options!.Cursor!)}");
        }

        if (!string.IsNullOrWhiteSpace(options?.SyncToken))
        {
            query.Add($"syncToken={Uri.EscapeDataString(options!.SyncToken!)}");
        }

        builder.Query = string.Join("&", query);
        return builder.Uri;
    }

    private static AssetType ParseAssetType(string? mediaType)
    {
        return mediaType?.ToLowerInvariant() switch
        {
            "image" => AssetType.Image,
            "video" => AssetType.Video,
            "live" or "livephoto" => AssetType.LivePhoto,
            _ => AssetType.Unknown
        };
    }
}

public sealed class PhotosServiceOptions
{
    public PhotosServiceOptions(int maxRetries = 3, TimeSpan? initialRetryDelay = null, TimeSpan? maxRetryDelay = null)
    {
        MaxRetries = maxRetries;
        InitialRetryDelay = initialRetryDelay ?? TimeSpan.FromMilliseconds(500);
        MaxRetryDelay = maxRetryDelay ?? TimeSpan.FromSeconds(8);
    }

    public int MaxRetries { get; }
    public TimeSpan InitialRetryDelay { get; }
    public TimeSpan MaxRetryDelay { get; }
}
