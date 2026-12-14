using Avalonia;
using System;

namespace Testra.App.Avalonia;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Services.StartupTrace.Mark("entry");
        App.PrepareStorage();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(Environment.GetEnvironmentVariable("TESTRA_RENDERER") == "auto"
                ? new Win32PlatformOptions()
                : new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
