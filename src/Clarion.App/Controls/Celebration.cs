using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>
/// Uma explosão curta de brilhos nas cores do app, para comemorar o fim de uma limpeza.
/// Dispara toda vez que <see cref="Trigger"/> muda para um número novo.
/// </summary>
public sealed class Celebration : FrameworkElement
{
    private static readonly Color[] s_colors =
    [
        Color.FromRgb(0x2D, 0xD4, 0xBF),
        Color.FromRgb(0x8B, 0x5C, 0xF6),
        Color.FromRgb(0xA7, 0xF3, 0xD0),
        Color.FromRgb(0xC4, 0xB5, 0xFD),
        Colors.White,
    ];

    public static readonly DependencyProperty TriggerProperty = DependencyProperty.Register(
        nameof(Trigger), typeof(int), typeof(Celebration), new PropertyMetadata(0, OnTriggerChanged));

    private readonly List<Particle> _particles = [];
    private readonly Random _random = new();
    private TimeSpan? _start;
    private TimeSpan _last;

    public Celebration() => IsHitTestVisible = false;

    public int Trigger
    {
        get => (int)GetValue(TriggerProperty);
        set => SetValue(TriggerProperty, value);
    }

    /// <summary>Ponto de origem, de 0 a 1 em cada eixo (padrão: canto esquerdo, meio).</summary>
    public Point Origin { get; set; } = new(0.08, 0.5);

    private static void OnTriggerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is int value && value > 0)
        {
            ((Celebration)d).Burst();
        }
    }

    private void Burst()
    {
        _particles.Clear();
        for (var i = 0; i < 46; i++)
        {
            var angle = _random.NextDouble() * Math.PI * 2;
            var speed = 140 + (_random.NextDouble() * 320);
            _particles.Add(new Particle
            {
                VelocityX = Math.Cos(angle) * speed,
                VelocityY = (Math.Sin(angle) * speed) - 120,
                Size = 3 + (_random.NextDouble() * 6),
                Spin = (_random.NextDouble() - 0.5) * 8,
                Color = s_colors[_random.Next(s_colors.Length)],
                Sparkle = _random.NextDouble() < 0.4,
                Life = 1.1 + (_random.NextDouble() * 0.7),
            });
        }

        if (_start is null)
        {
            CompositionTarget.Rendering += OnFrame;
        }

        _start = null;
        _last = TimeSpan.Zero;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        _start ??= now;
        var dt = _last == TimeSpan.Zero ? 0 : (now - _last).TotalSeconds;
        _last = now;

        var alive = false;
        foreach (var p in _particles)
        {
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                continue;
            }

            alive = true;
            p.VelocityY += 420 * dt; // gravidade
            p.VelocityX *= 1 - (1.6 * dt); // resistência do ar
            p.X += p.VelocityX * dt;
            p.Y += p.VelocityY * dt;
            p.Angle += p.Spin * dt;
        }

        InvalidateVisual();
        if (!alive)
        {
            CompositionTarget.Rendering -= OnFrame;
            _particles.Clear();
            _start = null;
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var origin = new Point(ActualWidth * Origin.X, ActualHeight * Origin.Y);
        foreach (var p in _particles)
        {
            if (p.Age >= p.Life)
            {
                continue;
            }

            var fade = 1 - Math.Pow(p.Age / p.Life, 2);
            var brush = new SolidColorBrush(Color.FromArgb((byte)(255 * fade), p.Color.R, p.Color.G, p.Color.B));
            brush.Freeze();
            var center = new Point(origin.X + p.X, origin.Y + p.Y);

            if (p.Sparkle)
            {
                drawingContext.PushTransform(new RotateTransform(p.Angle * 57.3, center.X, center.Y));
                drawingContext.DrawGeometry(brush, null, SparkleAt(center, p.Size * 1.4));
                drawingContext.Pop();
            }
            else
            {
                drawingContext.DrawEllipse(brush, null, center, p.Size / 2, p.Size / 2);
            }
        }
    }

    // Mesma estrela de quatro pontas da logo, em miniatura. Quanto menor a cintura, mais finas as pontas.
    internal static StreamGeometry SparkleAt(Point c, double r, double waist = 0.22)
    {
        var k = r * waist;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(c.X, c.Y - r), true, true);
            ctx.QuadraticBezierTo(new Point(c.X + k, c.Y - k), new Point(c.X + r, c.Y), true, false);
            ctx.QuadraticBezierTo(new Point(c.X + k, c.Y + k), new Point(c.X, c.Y + r), true, false);
            ctx.QuadraticBezierTo(new Point(c.X - k, c.Y + k), new Point(c.X - r, c.Y), true, false);
            ctx.QuadraticBezierTo(new Point(c.X - k, c.Y - k), new Point(c.X, c.Y - r), true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private sealed class Particle
    {
        public double X { get; set; }

        public double Y { get; set; }

        public double VelocityX { get; set; }

        public double VelocityY { get; set; }

        public double Size { get; init; }

        public double Angle { get; set; }

        public double Spin { get; init; }

        public double Age { get; set; }

        public double Life { get; init; }

        public bool Sparkle { get; init; }

        public Color Color { get; init; }
    }
}
