using System.IO;
using System.Text.Json;

namespace PhotosSharp.Core.Auth;

/// <summary>
/// File-based credential store; pair with a real <see cref="ICredentialProtector"/> for encryption at rest.
/// </summary>
public sealed class FileCredentialStore : ICredentialStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly string _rootPath;
    private readonly ICredentialProtector _protector;

    public FileCredentialStore(string? rootPath = null, ICredentialProtector? protector = null)
    {
        _rootPath = rootPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhotosSharp", "credentials");
        _protector = protector ?? new NoOpCredentialProtector();
    }

    public async Task SaveAsync(string accountId, AuthSessionSnapshot snapshot, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_rootPath);
        var target = GetPath(accountId);

        var json = JsonSerializer.Serialize(snapshot, SerializerOptions);
        var plaintext = System.Text.Encoding.UTF8.GetBytes(json);
        var protectedBytes = _protector.Protect(plaintext);

        await File.WriteAllBytesAsync(target, protectedBytes, cancellationToken).ConfigureAwait(false);
    }

    public async Task<AuthSessionSnapshot?> LoadAsync(string accountId, CancellationToken cancellationToken)
    {
        var path = GetPath(accountId);
        if (!File.Exists(path))
        {
            return null;
        }

        var protectedBytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var plaintext = _protector.Unprotect(protectedBytes);
        var json = System.Text.Encoding.UTF8.GetString(plaintext);

        return JsonSerializer.Deserialize<AuthSessionSnapshot>(json, SerializerOptions);
    }

    public Task RemoveAsync(string accountId, CancellationToken cancellationToken)
    {
        var path = GetPath(accountId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetPath(string accountId) => Path.Combine(_rootPath, $"{SanitizeFileName(accountId)}.json");

    private static string SanitizeFileName(string accountId)
    {
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            accountId = accountId.Replace(invalid, '_');
        }

        return accountId;
    }
}
