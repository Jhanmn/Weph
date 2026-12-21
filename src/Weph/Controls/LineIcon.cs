using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Weph.Controls;

/// <summary>
/// Draws a line-art glyph authored on a 24×24 grid, scaled to the control size with a constant
/// on-screen stroke width. (Shape stretching would scale by the geometry's bounds instead.)
/// </summary>
public sealed class LineIcon : Control
{
    private const double GridSize = 24;

    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<LineIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<LineIcon, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<LineIcon, double>(nameof(StrokeThickness), 1.5);

    static LineIcon()
    {
        AffectsRender<LineIcon>(DataProperty, StrokeProperty, StrokeThicknessProperty, TextElement.ForegroundProperty);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>The line colour. When unset, the icon follows the inherited text foreground.</summary>
    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } data || (Stroke ?? GetValue(TextElement.ForegroundProperty)) is not { } stroke || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var scale = Math.Min(Bounds.Width, Bounds.Height) / GridSize;
        var offset = new Point((Bounds.Width - (GridSize * scale)) / 2, (Bounds.Height - (GridSize * scale)) / 2);
        var pen = new Pen(stroke, StrokeThickness / scale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y)))
        {
            context.DrawGeometry(null, pen, data);
        }
    }
}
