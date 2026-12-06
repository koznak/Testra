using Avalonia;
using Avalonia.Styling;

namespace Testra.App.Avalonia.Services;

public static class ThemeService
{
    public static IReadOnlyList<string> AvailableThemes { get; } = ["Dark", "Light"];

    public static void Apply(string? themeName)
    {
        var app = global::Avalonia.Application.Current;
        if (app is null)
        {
            return;
        }

        app.RequestedThemeVariant = IsLight(themeName)
            ? ThemeVariant.Light
            : ThemeVariant.Dark;
    }

    public static bool IsLight(string? themeName) =>
        string.Equals(themeName, "Light", StringComparison.OrdinalIgnoreCase);
}
