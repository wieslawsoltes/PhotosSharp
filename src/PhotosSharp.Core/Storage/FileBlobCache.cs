using System.Linq;
using System.Security.Cryptography;

namespace PhotosSharp.Core.Storage;

public sealed class FileBlobCache : IBlobCache
{
    private readonly string _rootPath;
    private readonly long _maxBytes;

    public FileBlobCache(string rootPath, long maxBytes)
    {
        if (maxBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        _rootPath = rootPath ?? throw new ArgumentNullException(nameof(rootPath));
        _maxBytes = maxBytes;
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<BlobWriteResult> WriteAsync(BlobDescriptor descriptor, Stream content, CancellationToken cancellationToken)
    {
        var path = GetPath(descriptor);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var tempPath = Path.Combine(Path.GetDirectoryName(path)!, Guid.NewGuid().ToString("N") + ".tmp");
        await using (var file = File.Create(tempPath))
        {
            await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        }

        var length = new FileInfo(tempPath).Length;
        File.Move(tempPath, path, overwrite: true);

        File.SetLastAccessTimeUtc(path, DateTime.UtcNow);

        await EvictIfNeededAsync(cancellationToken).ConfigureAwait(false);

        return new BlobWriteResult(descriptor, new BlobLocation(path, length, DateTimeOffset.UtcNow));
    }

    public Task<Stream?> OpenReadAsync(BlobDescriptor descriptor, CancellationToken cancellationToken)
    {
        var path = GetPath(descriptor);
        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        File.SetLastAccessTimeUtc(path, DateTime.UtcNow);
        Stream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Task.FromResult<Stream?>(stream);
    }

    public Task<long> GetTotalSizeAsync(CancellationToken cancellationToken)
    {
        long total = 0;
        if (!Directory.Exists(_rootPath))
        {
            return Task.FromResult(total);
        }

        foreach (var file in Directory.EnumerateFiles(_rootPath, "*", SearchOption.AllDirectories))
        {
            total += new FileInfo(file).Length;
        }

        return Task.FromResult(total);
    }

    public async Task<long> EvictIfNeededAsync(CancellationToken cancellationToken)
    {
        var total = await GetTotalSizeAsync(cancellationToken).ConfigureAwait(false);
        if (total <= _maxBytes)
        {
            return total;
        }

        var files = Directory.EnumerateFiles(_rootPath, "*", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .OrderBy(f => f.LastAccessTimeUtc)
            .ToList();

        foreach (var file in files)
        {
            var length = file.Length;
            file.Delete();
            total -= length;
            if (total <= _maxBytes)
            {
                break;
            }
        }

        return total;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        if (Directory.Exists(_rootPath))
        {
            Directory.Delete(_rootPath, recursive: true);
            Directory.CreateDirectory(_rootPath);
        }

        return Task.CompletedTask;
    }

    private string GetPath(BlobDescriptor descriptor)
    {
        var account = Sanitize(descriptor.AccountId);
        var asset = Sanitize(descriptor.AssetId);
        var variant = Sanitize(descriptor.Variant);
        return Path.Combine(_rootPath, account, asset, $"{variant}.bin");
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
