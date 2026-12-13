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

    public override void OnFrameworkInitializationCompleted()
    {
        var services = new ServiceCollection();
        services.AddTestraLogging();
        ApplicationLayer.AddApplication(services);
        services.AddInfrastructure();
        services.AddSingleton<IUiDispatcher, UiDispatcher>();
        services.AddSingleton<WorkbenchSessionStore>();
        services.AddSingleton<ModelProfileStore>();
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

    private static async Task InitializeStorageAsync()
    {
        try
        {
            await Task.Run(async () =>
            {
                using var scope = Services.CreateScope();
                var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
                await initializer.InitializeAsync();
                StartupTrace.Mark("database-ready");

                var settings = await scope.ServiceProvider
                    .GetRequiredService<IWorkspaceRepository>()
                    .GetSettingsAsync();

                await Dispatcher.UIThread.InvokeAsync(() => ThemeService.Apply(settings.Theme));
                StartupTrace.Mark("theme-ready");
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Storage initialization failed");
            await Dispatcher.UIThread.InvokeAsync(() => ThemeService.Apply("Dark"));
        }
    }
}
