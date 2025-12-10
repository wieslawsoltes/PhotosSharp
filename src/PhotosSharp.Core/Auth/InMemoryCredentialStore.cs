using System.Collections.Concurrent;

namespace PhotosSharp.Core.Auth;

public sealed class InMemoryCredentialStore : ICredentialStore
{
    private readonly ConcurrentDictionary<string, AuthSessionSnapshot> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public Task SaveAsync(string accountId, AuthSessionSnapshot snapshot, CancellationToken cancellationToken)
    {
        _sessions[accountId] = snapshot;
        return Task.CompletedTask;
    }

    public Task<AuthSessionSnapshot?> LoadAsync(string accountId, CancellationToken cancellationToken)
    {
        _sessions.TryGetValue(accountId, out var snapshot);
        return Task.FromResult<AuthSessionSnapshot?>(snapshot);
    }

    public Task RemoveAsync(string accountId, CancellationToken cancellationToken)
    {
        _sessions.TryRemove(accountId, out _);
        return Task.CompletedTask;
    }
}
