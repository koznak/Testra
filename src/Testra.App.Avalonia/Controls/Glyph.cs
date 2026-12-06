using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Testra.App.Avalonia.Controls;

/// <summary>
/// Draws a stroked vector icon from a 24x24 geometry.
/// <para>
/// Icons used to be text characters ("⚙", "◷", "⇩"). Those render with whatever font happens to
/// carry the glyph, so weight, size and optical alignment drifted between controls and platforms.
/// A single stroked-geometry control keeps every icon on the same grid, cap style and weight.
/// </para>
/// </summary>
public class Glyph : Control
{
    private const double DesignSize = 24d;

    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<Glyph, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<Glyph, IBrush?>(nameof(Foreground), inherits: true);

    /// <summary>
    /// Fallback stroke colour, used when no Foreground is inherited or set.
    /// <para>
    /// Glyph derives from Control rather than TemplatedControl, so it has no TextElement.Foreground
    /// to inherit from: an icon placed inside a button inherited nothing, drew nothing, and yet
    /// still reported its full size to the layout. That is why labels in icon buttons sat off
    /// centre - the empty icon slot was still reserving width. Registering the property as
    /// inheriting lets an explicit Foreground (or an ancestor's TextElement.Foreground) win, and
    /// this default keeps an unset icon visible instead of silently blank.
    /// </para>
    /// </summary>
    private static readonly IBrush FallbackForeground =
        new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xB2));

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<Glyph, double>(nameof(Size), 16d);

    /// <summary>Stroke width in device pixels, independent of the icon's size.</summary>
    public static readonly StyledProperty<double> WeightProperty =
        AvaloniaProperty.Register<Glyph, double>(nameof(Weight), 1.6d);

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<Glyph, IBrush?>(nameof(Fill));

    static Glyph()
    {
        AffectsMeasure<Glyph>(SizeProperty);
        AffectsRender<Glyph>(DataProperty, ForegroundProperty, FillProperty, SizeProperty, WeightProperty);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public double Weight
    {
        get => GetValue(WeightProperty);
        set => SetValue(WeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = Size;
        return new Size(size, size);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } geometry)
        {
            return;
        }

        var scale = Size / DesignSize;
        if (scale <= 0)
        {
            return;
        }

        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale));

        // The geometry lives in a 24x24 box; pre-dividing the pen keeps the stroke at the
        // requested pixel weight once the transform is applied.
        var stroke = Foreground ?? FallbackForeground;
        var pen = new Pen(stroke, Weight / scale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        context.DrawGeometry(Fill, pen, geometry);
    }
}
