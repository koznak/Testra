using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Xaml;
using Testra.App.WinUI.Services;
using Testra.App.WinUI.ViewModels;
using Testra.Infrastructure;
using Testra.Infrastructure.Persistence;
using ApplicationLayer = Testra.Application.DependencyInjection;

namespace Testra.App.WinUI;

public partial class App : Microsoft.UI.Xaml.Application
{
    private Window? _window;
    private IHost? _host;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            e.Handled = true;
        };
    }

    public static IServiceProvider Services { get; private set; } = null!;

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _host = Host.CreateDefaultBuilder()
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
        }

        _window = new MainWindow();
        _window.Activate();
    }
}
