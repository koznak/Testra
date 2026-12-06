using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Testra.Domain.Enums;

namespace Testra.App.Avalonia.Converters;

public sealed class BoolToOpacityConverter : IValueConverter
{
    public static readonly BoolToOpacityConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        var invert = parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase);
        if (invert) flag = !flag;
        return flag ? 1.0 : 0.0;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public static readonly InverseBoolConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;
}

public sealed class NullToBoolConverter : IValueConverter
{
    public static readonly NullToBoolConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasValue = value is not null && (value is not string s || !string.IsNullOrWhiteSpace(s));
        var invert = parameter is string p && p.Equals("Invert", StringComparison.OrdinalIgnoreCase);
        return invert ? !hasValue : hasValue;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class MethodToBrushConverter : IValueConverter
{
    public static readonly MethodToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new SolidColorBrush(MethodPalette.Solid(ToMethodName(value)));

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static string ToMethodName(object? value) => value switch
    {
        HttpMethodType t => t.ToString(),
        string s => s,
        _ => string.Empty
    };
}

/// <summary>Soft tinted background for a method pill.</summary>
public sealed class MethodToSoftBrushConverter : IValueConverter
{
    public static readonly MethodToSoftBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var name = value switch
        {
            HttpMethodType t => t.ToString(),
            string s => s,
            _ => string.Empty
        };
        return new SolidColorBrush(MethodPalette.Soft(name));
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class StatusCodeToBrushConverter : IValueConverter
{
    public static readonly StatusCodeToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var code = value as int?;
        var color = code switch
        {
            >= 200 and < 300 => Color.Parse("#34D399"),
            >= 300 and < 400 => Color.Parse("#FBBF24"),
            >= 400 => Color.Parse("#F87171"),
            _ => Color.Parse("#93A4BC")
        };
        return new SolidColorBrush(color);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

internal static class MethodPalette
{
    public static Color Solid(string? method) => method?.ToUpperInvariant() switch
    {
        "GET" => Color.Parse("#60A5FA"),
        "POST" => Color.Parse("#34D399"),
        "PUT" => Color.Parse("#FBBF24"),
        "PATCH" => Color.Parse("#C4B5FD"),
        "DELETE" => Color.Parse("#F87171"),
        "HEAD" or "OPTIONS" => Color.Parse("#9AA8BF"),
        _ => Color.Parse("#64748B")
    };

    public static Color Soft(string? method) => method?.ToUpperInvariant() switch
    {
        "GET" => Color.Parse("#2260A5FA"),
        "POST" => Color.Parse("#2234D399"),
        "PUT" => Color.Parse("#22FBBF24"),
        "PATCH" => Color.Parse("#22C4B5FD"),
        "DELETE" => Color.Parse("#22F87171"),
        "HEAD" or "OPTIONS" => Color.Parse("#1F9AA8BF"),
        _ => Color.Parse("#1F64748B")
    };
}
