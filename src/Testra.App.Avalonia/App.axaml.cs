using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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
    private IHost? _host;

    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        _host = Host.CreateDefaultBuilder()
            .UseDefaultServiceProvider(options =>
            {
                // Surface lifetime mistakes (singleton holding a DbContext) at startup
                // instead of as random multi-second freezes during operations.
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            })
            .ConfigureServices(services =>
            {
                services.AddTestraLogging();
                ApplicationLayer.AddApplication(services);
                services.AddInfrastructure();
                services.AddSingleton<IUiDispatcher, UiDispatcher>();
                services.AddTransient<MainViewModel>();
                services.AddTransient<EnvironmentManagerViewModel>();
                services.AddTransient<SettingsViewModel>();
            })
            .Build();

        Services = _host.Services;

        using (var scope = Services.CreateScope())
        {
            var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            await initializer.InitializeAsync();
            var settings = await scope.ServiceProvider.GetRequiredService<IWorkspaceRepository>().GetSettingsAsync();
            ThemeService.Apply(settings.Theme);
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow
            {
                DataContext = Services.GetRequiredService<MainViewModel>()
            };
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => _host?.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
