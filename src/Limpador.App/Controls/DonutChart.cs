using System.Collections;
using System.Windows;
using System.Windows.Media;
using Limpador.App.ViewModels;

namespace Limpador.App.Controls;

/// <summary>Gráfico de rosca com uma fatia por item, nas cores da paleta de gráficos.</summary>
public sealed class DonutChart : FrameworkElement
{
    private const double GapDegrees = 2.5;

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IEnumerable), typeof(DonutChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(DonutChart),
        new FrameworkPropertyMetadata(22.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(DonutChart),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable? Segments
    {
        get => (IEnumerable?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2)
        {
            return;
        }

        var radius = (size - Thickness) / 2;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        drawingContext.DrawEllipse(null, new Pen(TrackBrush, Thickness), center, radius, radius);

        var segments = Segments?.OfType<GroupSummary>().Where(s => s.Fraction > 0).ToList() ?? [];
        var angle = 0.0;
        foreach (var segment in segments)
        {
            var sweep = (segment.Fraction * 360) - (segments.Count > 1 ? GapDegrees : 0);
            if (sweep > 0.5)
            {
                var pen = new Pen(ChartPalette.BrushAt(segment.Index), Thickness) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
                drawingContext.DrawGeometry(null, pen, Arc(center, radius, angle, Math.Min(sweep, 359.9)));
            }

            angle += segment.Fraction * 360;
        }
    }

    private static StreamGeometry Arc(Point center, double radius, double startDegrees, double sweepDegrees)
    {
        static Point At(Point c, double r, double degrees)
        {
            var a = degrees * Math.PI / 180;
            return new Point(c.X + (r * Math.Sin(a)), c.Y - (r * Math.Cos(a)));
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(At(center, radius, startDegrees), isFilled: false, isClosed: false);
            context.ArcTo(At(center, radius, startDegrees + sweepDegrees), new Size(radius, radius), 0, sweepDegrees > 180,
                SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }
}

/// <summary>Cores fixas dos gráficos de categorias (funcionam nos dois temas).</summary>
public static class ChartPalette
{
    private static readonly Brush[] s_brushes =
    [
        Freeze("#2DD4BF"), Freeze("#8B5CF6"), Freeze("#38BDF8"), Freeze("#F59E0B"), Freeze("#F472B6"), Freeze("#64748B"),
    ];

    public static Brush BrushAt(int index) => s_brushes[Math.Abs(index) % s_brushes.Length];

    private static SolidColorBrush Freeze(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
