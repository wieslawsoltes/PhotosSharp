using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PhotosSharp.Avalonia.Services;
using PhotosSharp.Avalonia.Diagnostics;
using PhotosSharp.Avalonia.ViewModels;
using PhotosSharp.Core.Auth;
using PhotosSharp.Core.Download;
using PhotosSharp.Core.Http;
using PhotosSharp.Core.Photos;
using PhotosSharp.Core.Storage;
using PhotosSharp.Core.Sync;

namespace PhotosSharp.Avalonia;

public partial class App : Application
{
    private ServiceProvider? _services;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _services = ConfigureServices();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = _services.GetRequiredService<MainViewModel>()
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton<DiagnosticLogProvider>();
        services.AddSingleton<ILoggerFactory>(sp =>
        {
            var provider = sp.GetRequiredService<DiagnosticLogProvider>();
            return LoggerFactory.Create(builder =>
            {
                builder.AddProvider(provider);
                builder.SetMinimumLevel(LogLevel.Information);
            });
        });
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

        services.AddSingleton<IAppleHttpClientFactory>(sp => new AppleHttpClientFactory());
        services.AddSingleton<ICredentialStore>(_ => new FileCredentialStore());
        services.AddSingleton<IAuthService, AppleAuthService>();
        services.AddSingleton<IPhotosService, ApplePhotosService>();
        services.AddSingleton<IMetadataStore>(_ =>
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhotosSharp", "metadata", "photos.db");
            return new SqliteMetadataStore(path);
        });
        services.AddSingleton<IBlobCache>(_ =>
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhotosSharp", "blobcache");
            return new FileBlobCache(root, maxBytes: 5L * 1024 * 1024 * 1024); // 5 GB
        });
        services.AddSingleton<AppleDownloadService>();
        services.AddSingleton<IConnectivityService, ConnectivityService>();
        services.AddSingleton<IDownloadService>(sp => new DownloadQueueService(sp.GetRequiredService<AppleDownloadService>(), sp.GetRequiredService<IConnectivityService>()));

        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<ISessionState, SessionState>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<SignInViewModel>();
        services.AddTransient<AlbumsViewModel>();
        services.AddTransient<PhotosViewModel>();
        services.AddSingleton<Func<AlbumsViewModel>>(sp => () => sp.GetRequiredService<AlbumsViewModel>());
        services.AddSingleton<Func<PhotosViewModel>>(sp => () => sp.GetRequiredService<PhotosViewModel>());
        services.AddTransient<DetailViewModel>();
        services.AddSingleton<Func<DetailViewModel>>(sp => () => sp.GetRequiredService<DetailViewModel>());
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<ISyncService, SyncService>();
        services.AddSingleton<Func<ISyncService>>(sp => () => sp.GetRequiredService<ISyncService>());

        return services.BuildServiceProvider();
    }
}
