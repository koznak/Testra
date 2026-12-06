using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace Testra.App.WinUI.Converters;

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var flag = value is true;
        if (parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is Visibility.Visible;
}

public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var hasText = value is string s && !string.IsNullOrWhiteSpace(s);
        if (parameter is string p && p.Equals("Invert", StringComparison.OrdinalIgnoreCase))
        {
            hasText = !hasText;
        }

        return hasText ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

public sealed class MethodToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var method = value?.ToString()?.ToUpperInvariant();
        var color = method switch
        {
            "GET" => Windows.UI.Color.FromArgb(255, 96, 165, 250),
            "POST" => Windows.UI.Color.FromArgb(255, 52, 211, 153),
            "PUT" => Windows.UI.Color.FromArgb(255, 251, 191, 36),
            "PATCH" => Windows.UI.Color.FromArgb(255, 196, 181, 253),
            "DELETE" => Windows.UI.Color.FromArgb(255, 248, 113, 113),
            "HEAD" or "OPTIONS" => Windows.UI.Color.FromArgb(255, 154, 168, 191),
            _ => Windows.UI.Color.FromArgb(255, 92, 107, 130)
        };

        return new Microsoft.UI.Xaml.Media.SolidColorBrush(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
