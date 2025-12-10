using System.Net;
using Avalonia.Headless.XUnit;
using PhotosSharp.Avalonia.Services;
using PhotosSharp.Avalonia.ViewModels;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Download;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;
using PhotosSharp.Core.Sync;

namespace PhotosSharp.Avalonia.Tests;

public class NavigationTests
{
    [AvaloniaFact]
    public void Navigation_DefaultsToSignIn()
    {
        var nav = new NavigationService();
        var signIn = new SignInViewModel(new StubAuthService(), nav, new SessionState(), () => new AlbumsViewModel(new StubPhotosService(), new SessionState(), new StubMetadataStore(), new ConnectivityService(), nav, () => new PhotosViewModel(new StubPhotosService(), new SessionState(), nav, () => new DetailViewModel(nav), new StubMetadataStore(), new ConnectivityService()), () => new StubSyncService()));
        var main = new MainViewModel(nav, signIn, new SettingsViewModel(new StubBlobCache(), new StubMetadataStore(), new SessionState(), new ConnectivityService(), new PhotosSharp.Avalonia.Diagnostics.DiagnosticLogProvider()));

        Assert.Same(signIn, nav.CurrentViewModel);
    }

    private sealed class StubSyncService : ISyncService
    {
        public Task<SyncResult> FullSyncAsync(AuthSession session, bool downloadThumbnails = true, IProgress<SyncProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SyncResult(0, 0, null, null));
        }

        public Task<SyncResult> IncrementalSyncAsync(AuthSession session, bool downloadThumbnails = true, IProgress<SyncProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SyncResult(0, 0, null, null));
        }
    }

    [AvaloniaFact]
    public void SettingsNavigation_Works()
    {
        var nav = new NavigationService();
        var signIn = new SignInViewModel(new StubAuthService(), nav, new SessionState(), () => new AlbumsViewModel(new StubPhotosService(), new SessionState(), new StubMetadataStore(), new ConnectivityService(), nav, () => new PhotosViewModel(new StubPhotosService(), new SessionState(), nav, () => new DetailViewModel(nav), new StubMetadataStore(), new ConnectivityService()), () => new StubSyncService()));
        var settings = new SettingsViewModel(new StubBlobCache(), new StubMetadataStore(), new SessionState(), new ConnectivityService(), new PhotosSharp.Avalonia.Diagnostics.DiagnosticLogProvider());
        var main = new MainViewModel(nav, signIn, settings);

        main.OpenSettingsCommand.Execute(null);

        Assert.Same(settings, nav.CurrentViewModel);
    }

    private sealed class StubAuthService : IAuthService
    {
        public Task<AuthResult> SignInAsync(AuthCredentials credentials, AuthOptions options, CancellationToken cancellationToken = default)
        {
            var session = new AuthSession(credentials.AppleId, "dsid", new CookieContainer(), DateTimeOffset.UtcNow.AddHours(1), "trust", new Uri("https://example.com/"));
            return Task.FromResult(AuthResult.Success(session));
        }

        public Task<AuthSession> SubmitTwoFactorCodeAsync(TwoFactorChallenge challenge, string verificationCode, AuthOptions options, CancellationToken cancellationToken = default)
        {
            var session = new AuthSession(challenge.AppleId, "dsid", new CookieContainer(), DateTimeOffset.UtcNow.AddHours(1), "trust", new Uri("https://example.com/"));
            return Task.FromResult(session);
        }
    }

    private sealed class StubPhotosService : IPhotosService
    {
        public Task<SyncPage<Album>> GetAlbumsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SyncPage<Album>(Array.Empty<Album>(), null, null));
        }

        public Task<SyncPage<Asset>> GetAlbumAssetsAsync(AuthSession session, string albumId, PagingOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SyncPage<Asset>(Array.Empty<Asset>(), null, null));
        }

        public Task<Asset?> GetAssetDetailsAsync(AuthSession session, string assetId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Asset?>(null);
        }

        public Task<SyncPage<Asset>> GetAssetsAsync(AuthSession session, PagingOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SyncPage<Asset>(Array.Empty<Asset>(), null, null));
        }
    }

    private sealed class StubBlobCache : IBlobCache
    {
        public Task ClearAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<long> EvictIfNeededAsync(CancellationToken cancellationToken) => Task.FromResult(0L);
        public Task<long> GetTotalSizeAsync(CancellationToken cancellationToken) => Task.FromResult(0L);
        public Task<Stream?> OpenReadAsync(BlobDescriptor descriptor, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);
        public Task<BlobWriteResult> WriteAsync(BlobDescriptor descriptor, Stream content, CancellationToken cancellationToken) => Task.FromResult(new BlobWriteResult(descriptor, new BlobLocation(string.Empty, 0, DateTimeOffset.UtcNow)));
    }

    private sealed class StubMetadataStore : IMetadataStore
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<IReadOnlyList<Album>> GetAlbumsAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Album>>(Array.Empty<Album>());
        public Task<IReadOnlyList<Asset>> GetAssetsAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Asset>>(Array.Empty<Asset>());
        public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveAlbumsAsync(string accountId, IEnumerable<Album> albums, string? syncToken, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveAssetsAsync(string accountId, IEnumerable<Asset> assets, string? syncToken, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<SyncState?> GetSyncStateAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<SyncState?>(null);
    }

}
