using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using Testra.App.Avalonia;
using Testra.App.Avalonia.ViewModels;

internal static class Program
{
    [STAThread]
    public static int Main()
    {
        var home = Directory.CreateTempSubdirectory("testra-ui-");
        Environment.SetEnvironmentVariable("TESTRA_DATA_HOME", home.FullName);
        Environment.SetEnvironmentVariable("TESTRA_OAUTH_PROFILES", null);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        var server = builder.Build();
        server.Urls.Add("http://127.0.0.1:0");
        var large = new { text = new string('x', 512 * 1024) };
        server.MapGet("/small", () => new { id = 7 });
        server.MapGet("/large", () => large);
        server.StartAsync().GetAwaiter().GetResult();
        try
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
                .AfterSetup(_ => Dispatcher.UIThread.Post(() => Measure(server.Urls.Single())))
                .StartWithClassicDesktopLifetime([]);
        }
        finally
        {
            server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Console.Error.WriteLine($"Disposable workspace: {home.FullName}");
        }
    }

    private static async void Measure(string origin)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) throw new InvalidOperationException();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            while (desktop.MainWindow?.DataContext is not MainViewModel { StatusMessage: "Ready" })
                await Task.Delay(50, timeout.Token);
            var window = desktop.MainWindow!;
            var vm = (MainViewModel)window.DataContext!;
            vm.WorkbenchMode = WorkbenchMode.Request;
            var blank = vm.SelectedTab!;
            vm.OpenScratchTabCommand.Execute(null);
            var tab = vm.SelectedTab!;
            foreach (var size in new[] { "small", "large" })
            {
                tab.Url = $"{origin}/{size}";
                for (var i = 0; i <= 5; i++)
                {
                    await Frame(window, timeout.Token);
                    var timer = Stopwatch.StartNew();
                    await tab.SendCommand.ExecuteAsync(null);
                    await Frame(window, timeout.Token);
                    var sendMs = timer.Elapsed.TotalMilliseconds;
                    if (tab.LatestResponse?.Status != 200) throw new InvalidOperationException("Loopback send failed");
                    vm.SelectedTab = blank;
                    await Frame(window, timeout.Token);
                    timer.Restart();
                    vm.SelectedTab = tab;
                    await Frame(window, timeout.Token);
                    var switchMs = timer.Elapsed.TotalMilliseconds;
                    if (i > 0) Console.WriteLine(JsonSerializer.Serialize(new { size, i, sendMs, switchMs }));
                }
            }
            desktop.Shutdown();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            desktop.Shutdown(1);
        }
    }

    // Wait through one render opportunity. This measures UI latency, not physical display time.
    private static Task Frame(Window window, CancellationToken token)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.RequestAnimationFrame(_ => window.RequestAnimationFrame(_ => done.SetResult()));
        return done.Task.WaitAsync(token);
    }
}
