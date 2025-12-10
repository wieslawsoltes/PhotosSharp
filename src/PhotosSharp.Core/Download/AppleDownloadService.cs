using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Http;
using PhotosSharp.Core.Logging;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;

namespace PhotosSharp.Core.Download;

/// <summary>
/// Downloads media resources with resume support, retries, and checksum verification.
/// </summary>
public sealed class AppleDownloadService : IDownloadService
{
    private readonly IAppleHttpClientFactory _clientFactory;
    private readonly IBlobCache _blobCache;
    private readonly ILogger<AppleDownloadService> _logger;
    private readonly DownloadOptions _options;

    public AppleDownloadService(IAppleHttpClientFactory clientFactory, IBlobCache blobCache, ILogger<AppleDownloadService> logger, DownloadOptions? options = null)
    {
        _clientFactory = clientFactory;
        _blobCache = blobCache;
        _logger = logger;
        _options = options ?? new DownloadOptions();
        Directory.CreateDirectory(_options.TempRoot);
    }

    public async Task<BlobWriteResult> DownloadAsync(AuthSession session, BlobDescriptor descriptor, MediaResource resource, IProgress<DownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(descriptor);
        using var scope = Logging.LogContext.BeginCorrelationScope(_logger, Logging.LogContext.NewCorrelationId(), session.AccountId);
        _logger.LogInformation("Downloading {ResourceId} for asset {AssetId} variant {Variant}.", resource.Id, descriptor.AssetId, descriptor.Variant);

        var tempPath = GetTempPath(descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);

        var attempt = 0;
        var delay = _options.InitialRetryDelay;

        while (true)
        {
            attempt++;

            try
            {
                return await DownloadInternalAsync(session, descriptor, resource, tempPath, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (ShouldRetry(ex.StatusCode) && attempt < _options.MaxRetries)
            {
                _logger.LogWarning(ex, "Transient download error (status {Status}) on attempt {Attempt}/{MaxRetries}. Retrying after {Delay}.", ex.StatusCode, attempt, _options.MaxRetries, delay);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, _options.MaxRetryDelay.TotalMilliseconds));
                continue;
            }
        }
    }

    private async Task<BlobWriteResult> DownloadInternalAsync(AuthSession session, BlobDescriptor descriptor, MediaResource resource, string tempPath, IProgress<DownloadProgress>? progress, CancellationToken cancellationToken)
    {
        var cookies = session.Cookies;
        using var client = _clientFactory.Create(cookies);

        var existingLength = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;

        using var request = new HttpRequestMessage(HttpMethod.Get, resource.Url);
        if (existingLength > 0)
        {
            request.Headers.Range = new RangeHeaderValue(existingLength, null);
        }

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
        {
            throw new UnauthorizedAccessException($"Download unauthorized. Status: {response.StatusCode}");
        }

        if (existingLength > 0 && response.StatusCode == HttpStatusCode.OK)
        {
            // Server did not honor range; restart download.
            _logger.LogInformation("Server returned 200; discarding partial file for {Descriptor}.", descriptor);
            File.Delete(tempPath);
            return await DownloadInternalAsync(session, descriptor, resource, tempPath, progress, cancellationToken).ConfigureAwait(false);
        }

        response.EnsureSuccessStatusCode();

        var total = ResolveTotalBytes(existingLength, response);

        await using (var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var fileStream = new FileStream(tempPath, FileMode.Append, FileAccess.Write, FileShare.None, _options.BufferSize, useAsync: true))
        {
            var buffer = ArrayPool<byte>.Shared.Rent(_options.BufferSize);
            try
            {
                int read;
                long downloaded = existingLength;

                while ((read = await responseStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    downloaded += read;
                    progress?.Report(new DownloadProgress(downloaded, total));
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        var finalLength = new FileInfo(tempPath).Length;
        if (total.HasValue && finalLength != total.Value)
        {
            throw new HttpRequestException($"Download incomplete. Expected {total} bytes, got {finalLength}.", null, response.StatusCode);
        }

        await VerifyChecksumAsync(tempPath, resource, cancellationToken).ConfigureAwait(false);

        await using var completed = File.OpenRead(tempPath);
        var result = await _blobCache.WriteAsync(descriptor, completed, cancellationToken).ConfigureAwait(false);

        File.Delete(tempPath);

        return result;
    }

    private static bool ShouldRetry(HttpStatusCode? statusCode)
    {
        if (statusCode is null) return false;
        var numeric = (int)statusCode.Value;
        return statusCode.Value == HttpStatusCode.TooManyRequests || (numeric >= 500 && numeric <= 599);
    }

    private long? ResolveTotalBytes(long existingLength, HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentRange is { } contentRange && contentRange.HasLength)
        {
            return contentRange.Length;
        }

        if (response.Content.Headers.ContentLength.HasValue)
        {
            return existingLength + response.Content.Headers.ContentLength.Value;
        }

        return null;
    }

    private async Task VerifyChecksumAsync(string filePath, MediaResource resource, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(resource.Checksum) || string.IsNullOrWhiteSpace(resource.ChecksumAlgorithm))
        {
            return;
        }

        string computed;
        switch (resource.ChecksumAlgorithm.ToLowerInvariant())
        {
            case "sha1":
                computed = await ComputeHashAsync(filePath, SHA1.Create(), cancellationToken).ConfigureAwait(false);
                break;
            case "md5":
                computed = await ComputeHashAsync(filePath, MD5.Create(), cancellationToken).ConfigureAwait(false);
                break;
            default:
                _logger.LogWarning("Unsupported checksum algorithm {Algorithm}; skipping verification.", resource.ChecksumAlgorithm);
                return;
        }

        if (!string.Equals(computed, resource.Checksum, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Checksum mismatch for {filePath}. Expected {resource.Checksum}, got {computed}.");
        }
    }

    private static async Task<string> ComputeHashAsync(string filePath, HashAlgorithm algorithm, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await algorithm.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private string GetTempPath(BlobDescriptor descriptor)
    {
        var account = Sanitize(descriptor.AccountId);
        var asset = Sanitize(descriptor.AssetId);
        var variant = Sanitize(descriptor.Variant);
        return Path.Combine(_options.TempRoot, account, asset, $"{variant}.part");
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        Span<char> buffer = value.ToCharArray();
        for (var i = 0; i < buffer.Length; i++)
        {
            if (invalid.Contains(buffer[i]))
            {
                buffer[i] = '_';
            }
        }

        return new string(buffer);
    }
}
