using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Testra.App.Avalonia.Services;
using Testra.App.Avalonia.ViewModels;
using Testra.App.Avalonia.Views;
using Testra.Application.Abstractions.Persistence;
using Testra.Infrastructure;
using Testra.Infrastructure.Persistence;
using ApplicationLayer = Testra.Application.DependencyInjection;

namespace Testra.App.Avalonia;

public partial class App : global::Avalonia.Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    /// <summary>
    /// Signals when database initialization and theme application have completed.
    /// The UI awaits this before issuing its first query, so startup work can run
    /// in the background without racing the window.
    /// </summary>
    public static Task StorageReady { get; private set; } = Task.CompletedTask;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        StartupTrace.Mark("resources-loaded");
    }

    // Overlap EF model and database initialization with platform and resource loading.
    // No Avalonia objects or dispatcher access on the worker.
    private static readonly Lazy<Task<ServiceProvider>> Bootstrap = new(() => Task.Run(BuildServices));
    internal static Guid InitialWorkspace { get; private set; }
    private static Task<string?> _theme = Task.FromResult<string?>(null);

    internal static void PrepareStorage() => _ = Bootstrap.Value;

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddTestraLogging();
        ApplicationLayer.AddApplication(services);
        services.AddInfrastructure();
        services.AddSingleton<IUiDispatcher, UiDispatcher>();
        services.AddSingleton<WorkbenchSessionStore>();
        services.AddSingleton<ModelProfileStore>();
        services.AddSingleton<ScenarioBaselines>();
        services.AddTransient<MainViewModel>();
        services.AddTransient<EnvironmentManagerViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Validate lifetimes at startup so a singleton cannot capture a scoped database context.
        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        Services = provider;
        StartupTrace.Mark("services-built");

        // Start storage initialization immediately, but do not block: the window is
        // shown right away and awaits this task before touching the database.
        _theme = LoadThemeAsync();
        return provider;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var provider = Bootstrap.Value.GetAwaiter().GetResult();
        StorageReady = InitializeStorageAsync();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow
            {
                DataContext = Services.GetRequiredService<MainViewModel>()
            };
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => provider.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Task<string?> LoadThemeAsync() => Task.Run<string?>(async () =>
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        StartupTrace.Mark("database-ready");
        var repository = scope.ServiceProvider.GetRequiredService<IWorkspaceRepository>();
        var settings = await repository.GetSettingsAsync();
        InitialWorkspace = (await repository.GetDefaultAsync()).Id;
        return settings.Theme;
    });

    private static async Task InitializeStorageAsync()
    {
        try
        {
            var theme = await _theme;
            await Dispatcher.UIThread.InvokeAsync(() => ThemeService.Apply(theme));
            StartupTrace.Mark("theme-ready");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Storage initialization failed");
            await Dispatcher.UIThread.InvokeAsync(() => ThemeService.Apply("Dark"));
        }
    }
}
