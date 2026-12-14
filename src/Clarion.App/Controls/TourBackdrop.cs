using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>
/// O fundo do tour: escurece a janela inteira menos um "buraco" de luz em volta do que está sendo
/// mostrado. O buraco desliza e muda de tamanho entre um passo e outro, tem um aro com o gradiente
/// da marca e ondas que pulsam para chamar atenção. Também desenha o rastro de brilhos da Clari
/// quando ela voa de um ponto para outro.
/// </summary>
public sealed class TourBackdrop : FrameworkElement
{
    private const double MoveSeconds = 0.6;

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);

    private readonly List<Trail> _trail = [];
    private readonly Random _random = new();
    private Rect _from = Rect.Empty;
    private Rect _to = Rect.Empty;
    private Rect _hole = Rect.Empty;
    private double _moveAge = MoveSeconds;
    private double _time;
    private double _shade;
    private bool _visible;
    private bool _running;
    private TimeSpan _last;

    public TourBackdrop()
    {
        Unloaded += (_, _) => SetRunning(false);
    }

    /// <summary>Mostra ou esconde o escurecimento (com transição).</summary>
    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (visible)
        {
            SetRunning(true);
        }
    }

    /// <summary>Move o buraco de luz para <paramref name="target"/> (vazio: sem destaque, só escurece).</summary>
    public void MoveTo(Rect target)
    {
        _from = _hole.IsEmpty ? Collapse(target) : _hole;
        _to = target.IsEmpty ? Collapse(_hole.IsEmpty ? new Rect(RenderSize) : _hole) : target;
        _moveAge = Animated ? 0 : MoveSeconds;
        SetRunning(true);
    }

    /// <summary>Solta um brilho do rastro da Clari nesse ponto.</summary>
    public void AddTrail(Point at)
    {
        _trail.Add(new Trail
        {
            X = at.X + ((_random.NextDouble() - 0.5) * 18),
            Y = at.Y + ((_random.NextDouble() - 0.5) * 18),
            Life = 0.5 + (_random.NextDouble() * 0.4),
            Size = 3 + (_random.NextDouble() * 4),
            Color = _random.NextDouble() < 0.5 ? s_teal : s_violet,
            Star = _random.NextDouble() < 0.5,
        });
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    // Um retângulo de tamanho zero no meio de outro: o buraco "nasce" de um ponto.
    private static Rect Collapse(Rect r) => r.IsEmpty ? Rect.Empty : new Rect(r.X + (r.Width / 2), r.Y + (r.Height / 2), 0, 0);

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

        var dt = _last == TimeSpan.Zero ? 0 : Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        _time += dt;
        _shade = Animated
            ? Math.Clamp(_shade + (dt * (_visible ? 3.5 : -3.5)), 0, 1)
            : (_visible ? 1 : 0);

        _moveAge = Math.Min(MoveSeconds, _moveAge + dt);
        var t = EaseInOut(_moveAge / MoveSeconds);
        _hole = _to.IsEmpty
            ? Rect.Empty
            : _from.IsEmpty
                ? _to
                : new Rect(
                    Lerp(_from.X, _to.X, t), Lerp(_from.Y, _to.Y, t),
                    Lerp(_from.Width, _to.Width, t), Lerp(_from.Height, _to.Height, t));

        for (var i = _trail.Count - 1; i >= 0; i--)
        {
            _trail[i].Age += dt;
            _trail[i].Y += 18 * dt;
            if (_trail[i].Age >= _trail[i].Life)
            {
                _trail.RemoveAt(i);
            }
        }

        InvalidateVisual();
        if (!_visible && _shade <= 0)
        {
            _hole = Rect.Empty;
            _from = Rect.Empty;
            _to = Rect.Empty;
            _trail.Clear();
            SetRunning(false);
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_shade <= 0)
        {
            return;
        }

        var full = new Rect(RenderSize);
        var shade = new SolidColorBrush(Color.FromArgb((byte)(200 * _shade), 0x03, 0x04, 0x08));
        shade.Freeze();

        var hasHole = !_hole.IsEmpty && _hole.Width > 1 && _hole.Height > 1;
        var radius = hasHole ? Math.Min(22, Math.Min(_hole.Width, _hole.Height) / 2) : 0;
        Geometry geometry = hasHole
            ? new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(_hole, radius, radius))
            : new RectangleGeometry(full);
        geometry.Freeze();
        drawingContext.DrawGeometry(shade, null, geometry);

        if (hasHole)
        {
            // Aro com o gradiente da marca
            var ring = new LinearGradientBrush(WithAlpha(s_teal, _shade), WithAlpha(s_violet, _shade), 0);
            ring.Freeze();
            var pen = new Pen(ring, 2.5);
            pen.Freeze();
            drawingContext.DrawRoundedRectangle(null, pen, _hole, radius, radius);

            // Duas ondas que crescem e somem, defasadas
            for (var k = 0; k < 2; k++)
            {
                var phase = ((_time * 0.7) + (k * 0.5)) % 1;
                var grow = 4 + (phase * 18);
                var wave = new Pen(new SolidColorBrush(WithAlpha(s_teal, (1 - phase) * 0.45 * _shade)), 2);
                wave.Freeze();
                var r = _hole;
                r.Inflate(grow, grow);
                drawingContext.DrawRoundedRectangle(null, wave, r, radius + grow, radius + grow);
            }
        }

        foreach (var trail in _trail)
        {
            var fade = 1 - (trail.Age / trail.Life);
            var brush = new SolidColorBrush(WithAlpha(trail.Color, fade * _shade));
            brush.Freeze();
            var at = new Point(trail.X, trail.Y);
            if (trail.Star)
            {
                drawingContext.DrawGeometry(brush, null, Celebration.SparkleAt(at, trail.Size * 1.3));
            }
            else
            {
                drawingContext.DrawEllipse(brush, null, at, trail.Size / 2, trail.Size / 2);
            }
        }
    }

    private static double Lerp(double a, double b, double t) => a + ((b - a) * t);

    private static double EaseInOut(double t) => t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow((-2 * t) + 2, 3) / 2);

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B);

    private sealed class Trail
    {
        public double X { get; init; }

        public double Y { get; set; }

        public double Life { get; init; }

        public double Age { get; set; }

        public double Size { get; init; }

        public Color Color { get; init; }

        public bool Star { get; init; }
    }
}
