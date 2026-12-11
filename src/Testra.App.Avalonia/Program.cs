using Avalonia;
using System;

namespace Testra.App.Avalonia;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Services.StartupTrace.Mark("entry");
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
