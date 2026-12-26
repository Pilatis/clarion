using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>
/// Um anel que fica girando enquanto algo está em andamento: um "cometa" com as cores da marca
/// dá voltas, acelerando e desacelerando, com uma cabeça brilhante. Gira mesmo quando a
/// porcentagem demora a subir, para mostrar que o app não travou. Só anima enquanto está na tela.
/// </summary>
public sealed class BusyRing : FrameworkElement
{
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(BusyRing), new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private const int Segments = 28;

    private double _time;
    private TimeSpan _last;
    private bool _running;

    public BusyRing()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => SetRunning(IsVisible);
        Unloaded += (_, _) => SetRunning(false);
        Loaded += (_, _) => SetRunning(IsVisible);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    private void SetRunning(bool value)
    {
        if (value == _running)
        {
            return;
        }

        _running = value;
        _last = TimeSpan.Zero;
        if (value)
        {
            CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last)
        {
            return;
        }

        _time += _last == TimeSpan.Zero ? 0 : Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0)
        {
            return;
        }

        var thickness = Thickness;
        var r = (size / 2) - thickness - 1;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        // Gira sempre, mesmo com "efeitos de animação" desligados no Windows: é o sinal de que o app não travou.
        const bool animated = true;

        // Trilho bem fraquinho
        var track = new Pen(Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)), thickness);
        track.Freeze();
        drawingContext.DrawEllipse(null, track, c, r, r);

        // A cabeça corre com velocidade variando; a cauda estica e encolhe
        var t = animated ? _time : 0.4;
        var head = (t * 2 * Math.PI * 0.85) + (Math.Sin(t * 2.6) * 0.6);
        var tail = (0.9 + (Math.Sin(t * 1.7) * 0.45)) * Math.PI;
        for (var i = 0; i < Segments; i++)
        {
            var a0 = head - (tail * (i + 1) / Segments);
            var a1 = head - (tail * i / Segments);
            var fade = 1 - ((double)i / Segments);
            var color = Mix(s_teal, s_violet, (double)i / Segments);
            var pen = new Pen(Frozen(Color.FromArgb((byte)(255 * fade * fade), color.R, color.G, color.B)), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            pen.Freeze();
            drawingContext.DrawLine(pen, At(c, r, a0), At(c, r, a1));
        }

        // Cabeça com brilho
        var tip = At(c, r, head);
        var glow = new RadialGradientBrush(Color.FromArgb(0x99, s_teal.R, s_teal.G, s_teal.B), Color.FromArgb(0, s_teal.R, s_teal.G, s_teal.B));
        glow.Freeze();
        drawingContext.DrawEllipse(glow, null, tip, thickness * 3, thickness * 3);
        drawingContext.DrawEllipse(Frozen(Colors.White), null, tip, thickness * 0.7, thickness * 0.7);
    }

    private static Point At(Point c, double r, double angle) => new(c.X + (Math.Cos(angle) * r), c.Y + (Math.Sin(angle) * r));

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + ((b.R - a.R) * t)), (byte)(a.G + ((b.G - a.G) * t)), (byte)(a.B + ((b.B - a.B) * t)));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
