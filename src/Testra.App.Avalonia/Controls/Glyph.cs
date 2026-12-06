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
        AvaloniaProperty.Register<Glyph, IBrush?>(nameof(Foreground));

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
        var pen = Foreground is { } brush
            ? new Pen(brush, Weight / scale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
            : null;

        context.DrawGeometry(Fill, pen, geometry);
    }
}
