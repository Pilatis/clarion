using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Limpador.App.Controls;

/// <summary>
/// Um feixe de luz que gira em volta de um anel enquanto a análise roda.
/// O rastro vai sumindo, como um radar.
/// </summary>
public sealed class ScanSweep : FrameworkElement
{
    private const int Steps = 28;
    private const double SweepDegrees = 110;

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(ScanSweep), new PropertyMetadata(false, OnIsActiveChanged));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(ScanSweep),
        new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(Color), typeof(ScanSweep),
        new FrameworkPropertyMetadata(Color.FromRgb(0x2D, 0xD4, 0xBF), FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly RotateTransform _rotation = new();

    public ScanSweep()
    {
        IsHitTestVisible = false;
        RenderTransform = _rotation;
        RenderTransformOrigin = new Point(0.5, 0.5);
        Opacity = 0;
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var sweep = (ScanSweep)d;
        if (e.NewValue is true)
        {
            sweep._rotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.4))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            });
            sweep.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.25)));
        }
        else
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(0.4));
            fade.Completed += (_, _) =>
            {
                if (!sweep.IsActive)
                {
                    sweep._rotation.BeginAnimation(RotateTransform.AngleProperty, null);
                }
            };
            sweep.BeginAnimation(OpacityProperty, fade);
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - Thickness) / 2;
        var step = SweepDegrees / Steps;

        // Do fim do rastro (transparente) até a cabeça do feixe (cor cheia), em pedaços curtos.
        for (var i = 0; i < Steps; i++)
        {
            var alpha = (byte)(255 * Math.Pow((i + 1) / (double)Steps, 2.2));
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, Color.R, Color.G, Color.B)), Thickness)
            {
                StartLineCap = PenLineCap.Flat,
                EndLineCap = i == Steps - 1 ? PenLineCap.Round : PenLineCap.Flat,
            };
            pen.Freeze();

            var start = -90 + (i * step);
            var end = start + step + 0.6; // leve sobreposição para não aparecer emenda
            drawingContext.DrawGeometry(null, pen, Arc(center, radius, start, end));
        }
    }

    private static StreamGeometry Arc(Point center, double radius, double fromDegrees, double toDegrees)
    {
        static Point At(Point c, double r, double degrees)
        {
            var rad = degrees * Math.PI / 180;
            return new Point(c.X + (r * Math.Cos(rad)), c.Y + (r * Math.Sin(rad)));
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(At(center, radius, fromDegrees), false, false);
            ctx.ArcTo(At(center, radius, toDegrees), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
        }

        geometry.Freeze();
        return geometry;
    }
}
