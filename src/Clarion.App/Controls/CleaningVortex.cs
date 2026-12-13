using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>
/// A animação da limpeza: pedaços de lixo (arquivos, pontos e brilhos) entram em espiral e são
/// absorvidos pelo anel da marca no centro. Cada <see cref="Pulse"/> novo solta uma onda de choque,
/// e quando <see cref="IsActive"/> volta a falso o anel faz uma última implosão e a animação para.
/// </summary>
public sealed class CleaningVortex : FrameworkElement
{
    private const double SpawnPerSecond = 30;

    private static readonly Color[] s_debris =
    [
        Color.FromRgb(0x2D, 0xD4, 0xBF),
        Color.FromRgb(0x8B, 0x5C, 0xF6),
        Color.FromRgb(0x38, 0xBD, 0xF8),
        Color.FromRgb(0xF5, 0x9E, 0x0B),
        Color.FromRgb(0xF4, 0x72, 0xB6),
        Color.FromRgb(0x94, 0xA3, 0xB8),
        Color.FromRgb(0x64, 0x74, 0x8B),
    ];

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(CleaningVortex), new PropertyMetadata(false, OnIsActiveChanged));

    public static readonly DependencyProperty PulseProperty = DependencyProperty.Register(
        nameof(Pulse), typeof(int), typeof(CleaningVortex), new PropertyMetadata(0, OnPulseChanged));

    private readonly List<Debris> _debris = [];
    private readonly List<Spark> _sparks = [];
    private readonly List<Wave> _waves = [];
    private readonly Random _random = new();
    private bool _running;
    private TimeSpan _last;
    private double _time;
    private double _spawnDebt;
    private double _glow;
    private double _intro;

    public CleaningVortex()
    {
        IsHitTestVisible = false;
        Unloaded += (_, _) => Stop();
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>Muda a cada categoria concluída; cada valor novo solta uma onda de choque.</summary>
    public int Pulse
    {
        get => (int)GetValue(PulseProperty);
        set => SetValue(PulseProperty, value);
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var vortex = (CleaningVortex)d;
        if ((bool)e.NewValue)
        {
            vortex._intro = 0;
            vortex.Start();
        }
        else if (vortex._running)
        {
            vortex.Implode();
        }
    }

    private static void OnPulseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var vortex = (CleaningVortex)d;
        if (vortex._running)
        {
            vortex._waves.Add(new Wave { Life = 0.9, Strength = 1 });
            vortex._glow = Math.Min(1.6, vortex._glow + 0.7);
            vortex.SparkBurst(14, 1);
        }
    }

    private void Start()
    {
        if (_running || !Animated)
        {
            InvalidateVisual();
            return;
        }

        _running = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        CompositionTarget.Rendering -= OnFrame;
        _debris.Clear();
        _sparks.Clear();
        _waves.Clear();
        InvalidateVisual();
    }

    private void Implode()
    {
        _waves.Add(new Wave { Life = 1.2, Strength = 1.6 });
        _glow = 1.8;
        SparkBurst(34, 1.6);
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last)
        {
            return; // o WPF às vezes chama duas vezes no mesmo quadro
        }

        var dt = _last == TimeSpan.Zero ? 0 : Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        _time += dt;
        _intro = Math.Min(1, _intro + (dt * (IsActive ? 1.6 : -1.2)));
        _glow = Math.Max(0, _glow - (dt * 1.4));

        if (IsActive)
        {
            _spawnDebt += SpawnPerSecond * dt;
            while (_spawnDebt >= 1)
            {
                _spawnDebt--;
                SpawnDebris();
            }
        }

        for (var i = _debris.Count - 1; i >= 0; i--)
        {
            var debris = _debris[i];
            debris.Age += dt;
            if (debris.Age >= debris.Life)
            {
                _debris.RemoveAt(i);
                _glow = Math.Min(1.4, _glow + 0.06);
                if (_random.NextDouble() < 0.5)
                {
                    SparkBurst(2, 0.5);
                }
            }
        }

        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var spark = _sparks[i];
            spark.Age += dt;
            spark.Distance += spark.Speed * dt;
            spark.Speed *= 1 - (2.8 * dt);
            if (spark.Age >= spark.Life)
            {
                _sparks.RemoveAt(i);
            }
        }

        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            _waves[i].Age += dt;
            if (_waves[i].Age >= _waves[i].Life)
            {
                _waves.RemoveAt(i);
            }
        }

        InvalidateVisual();
        if (!IsActive && _debris.Count == 0 && _sparks.Count == 0 && _waves.Count == 0 && _intro <= 0)
        {
            Stop();
        }
    }

    private void SpawnDebris()
    {
        var roll = _random.NextDouble();
        _debris.Add(new Debris
        {
            Kind = roll < 0.55 ? DebrisKind.File : roll < 0.85 ? DebrisKind.Dot : DebrisKind.Sparkle,
            StartAngle = _random.NextDouble() * Math.PI * 2,
            StartRadius = 0.85 + (_random.NextDouble() * 0.35),
            Turns = 0.35 + (_random.NextDouble() * 0.45),
            Size = 6 + (_random.NextDouble() * 8),
            Spin = (_random.NextDouble() - 0.5) * 9,
            Life = 1.3 + (_random.NextDouble() * 1.1),
            Color = s_debris[_random.Next(s_debris.Length)],
        });
    }

    private void SparkBurst(int count, double strength)
    {
        for (var i = 0; i < count; i++)
        {
            _sparks.Add(new Spark
            {
                Angle = _random.NextDouble() * Math.PI * 2,
                Speed = (60 + (_random.NextDouble() * 160)) * strength,
                Size = 2 + (_random.NextDouble() * 3.5),
                Life = 0.5 + (_random.NextDouble() * 0.5),
                Color = _random.NextDouble() < 0.5 ? s_teal : _random.NextDouble() < 0.6 ? s_violet : Colors.White,
                Sparkle = _random.NextDouble() < 0.35,
            });
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var center = new Point(w / 2, h / 2);
        var core = Math.Min(w, h) * 0.17;
        var reach = Math.Max(w, h) * 0.55;
        var intro = Animated ? Ease(_intro) : 1;

        // Brilho de fundo, que cresce quando o anel absorve algo
        var glowRadius = core * (2.6 + (_glow * 0.8)) * intro;
        if (glowRadius > 0)
        {
            var glow = new RadialGradientBrush(
                [
                    new GradientStop(WithAlpha(s_teal, 0.34 + (_glow * 0.18)), 0),
                    new GradientStop(WithAlpha(s_violet, 0.16), 0.55),
                    new GradientStop(WithAlpha(s_violet, 0), 1),
                ]);
            glow.Freeze();
            drawingContext.DrawEllipse(glow, null, center, glowRadius, glowRadius);
        }

        // Disco de acreção: arcos girando em sentidos opostos
        DrawOrbit(drawingContext, center, core * 1.75 * intro, _time * 1.3, s_teal, 0.38 * intro, 3);
        DrawOrbit(drawingContext, center, core * 2.45 * intro, -_time * 0.8, s_violet, 0.26 * intro, 4);

        // Lixo entrando em espiral
        foreach (var debris in _debris)
        {
            var t = debris.Age / debris.Life;
            var pull = Math.Pow(t, 2.1);
            var radius = (debris.StartRadius * reach * (1 - pull)) + (core * 0.15 * pull);
            var angle = debris.StartAngle + (debris.Turns * Math.PI * 2 * pull);
            var p = new Point(center.X + (Math.Cos(angle) * radius), center.Y + (Math.Sin(angle) * radius * 0.82));
            var scale = 1 - (0.85 * pull);
            var alpha = Math.Min(1, t / 0.12) * (t > 0.82 ? (1 - t) / 0.18 : 1);
            DrawDebris(drawingContext, debris, p, scale, alpha, debris.Spin * debris.Age);

            // Rastro curto que mostra a direção da sucção
            if (debris.Kind != DebrisKind.File && pull > 0.15)
            {
                var back = debris.StartAngle + (debris.Turns * Math.PI * 2 * Math.Pow(Math.Max(0, t - 0.06), 2.1));
                var backRadius = (debris.StartRadius * reach * (1 - Math.Pow(Math.Max(0, t - 0.06), 2.1))) + (core * 0.15 * pull);
                var tail = new Point(center.X + (Math.Cos(back) * backRadius), center.Y + (Math.Sin(back) * backRadius * 0.82));
                var pen = new Pen(new SolidColorBrush(WithAlpha(debris.Color, 0.35 * alpha)), debris.Size * scale * 0.35)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                pen.Freeze();
                drawingContext.DrawLine(pen, tail, p);
            }
        }

        // Ondas de choque
        foreach (var wave in _waves)
        {
            var t = wave.Age / wave.Life;
            var pen = new Pen(new SolidColorBrush(WithAlpha(s_teal, (1 - t) * 0.7)), 3 * (1 - t) * wave.Strength);
            pen.Freeze();
            var r = core * (1 + (t * 2.6 * wave.Strength));
            drawingContext.DrawEllipse(null, pen, center, r, r * 0.92);
        }

        // Anel da marca no centro
        DrawCore(drawingContext, center, core * (0.6 + (0.4 * intro)) * (1 + (_glow * 0.08)));

        // Faíscas da absorção
        foreach (var spark in _sparks)
        {
            var fade = 1 - (spark.Age / spark.Life);
            var p = new Point(
                center.X + (Math.Cos(spark.Angle) * (core * 0.7 + spark.Distance)),
                center.Y + (Math.Sin(spark.Angle) * (core * 0.7 + spark.Distance)));
            var brush = new SolidColorBrush(WithAlpha(spark.Color, fade));
            brush.Freeze();
            if (spark.Sparkle)
            {
                drawingContext.DrawGeometry(brush, null, Celebration.SparkleAt(p, spark.Size * 1.6));
            }
            else
            {
                drawingContext.DrawEllipse(brush, null, p, spark.Size / 2, spark.Size / 2);
            }
        }
    }

    private void DrawCore(DrawingContext dc, Point center, double radius)
    {
        var ring = new LinearGradientBrush(s_teal, s_violet, 45);
        ring.Freeze();
        var pen = new Pen(ring, radius * 0.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();

        // Abertura do anel, como na logo, girando devagar
        var start = (_time * 70) - 40;
        dc.PushTransform(new RotateTransform(start, center.X, center.Y));
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var a0 = -Math.PI / 2 + 0.5;
            var a1 = -Math.PI / 2 + (Math.PI * 2) - 0.5;
            ctx.BeginFigure(new Point(center.X + (Math.Cos(a0) * radius), center.Y + (Math.Sin(a0) * radius)), false, false);
            ctx.ArcTo(
                new Point(center.X + (Math.Cos(a1) * radius), center.Y + (Math.Sin(a1) * radius)),
                new Size(radius, radius), 0, true, SweepDirection.Clockwise, true, false);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
        dc.Pop();

        // Brilho de quatro pontas no meio, pulsando com a absorção
        var sparkle = new SolidColorBrush(WithAlpha(Colors.White, 0.85 + (Math.Min(1, _glow) * 0.15)));
        sparkle.Freeze();
        var size = radius * (0.42 + (Math.Sin(_time * 5) * 0.04) + (_glow * 0.12));
        dc.DrawGeometry(sparkle, null, Celebration.SparkleAt(center, size));
    }

    private static void DrawOrbit(DrawingContext dc, Point center, double radius, double rotation, Color color, double alpha, int arcs)
    {
        if (radius <= 0 || alpha <= 0)
        {
            return;
        }

        var pen = new Pen(new SolidColorBrush(WithAlpha(color, alpha)), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var step = Math.PI * 2 / arcs;
            for (var i = 0; i < arcs; i++)
            {
                var a0 = rotation + (i * step);
                var a1 = a0 + (step * 0.55);
                ctx.BeginFigure(new Point(center.X + (Math.Cos(a0) * radius), center.Y + (Math.Sin(a0) * radius * 0.82)), false, false);
                ctx.ArcTo(
                    new Point(center.X + (Math.Cos(a1) * radius), center.Y + (Math.Sin(a1) * radius * 0.82)),
                    new Size(radius, radius * 0.82), 0, false, SweepDirection.Clockwise, true, false);
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private static void DrawDebris(DrawingContext dc, Debris debris, Point p, double scale, double alpha, double angle)
    {
        var size = debris.Size * scale;
        var fill = new SolidColorBrush(WithAlpha(debris.Color, alpha));
        fill.Freeze();
        switch (debris.Kind)
        {
            case DebrisKind.File:
            {
                // Um arquivo: retângulo com o canto dobrado e duas linhas de "texto"
                var fw = size;
                var fh = size * 1.28;
                var fold = fw * 0.34;
                dc.PushTransform(new RotateTransform(angle * 57.3, p.X, p.Y));
                var body = new StreamGeometry();
                using (var ctx = body.Open())
                {
                    var l = p.X - (fw / 2);
                    var t = p.Y - (fh / 2);
                    ctx.BeginFigure(new Point(l, t), true, true);
                    ctx.LineTo(new Point(l + fw - fold, t), false, false);
                    ctx.LineTo(new Point(l + fw, t + fold), false, false);
                    ctx.LineTo(new Point(l + fw, t + fh), false, false);
                    ctx.LineTo(new Point(l, t + fh), false, false);
                }

                body.Freeze();
                dc.DrawGeometry(fill, null, body);
                var lines = new Pen(new SolidColorBrush(WithAlpha(Colors.White, alpha * 0.55)), Math.Max(0.6, size * 0.1));
                lines.Freeze();
                var left = p.X - (fw * 0.28);
                dc.DrawLine(lines, new Point(left, p.Y + (fh * 0.05)), new Point(p.X + (fw * 0.28), p.Y + (fh * 0.05)));
                dc.DrawLine(lines, new Point(left, p.Y + (fh * 0.25)), new Point(p.X + (fw * 0.12), p.Y + (fh * 0.25)));
                dc.Pop();
                break;
            }

            case DebrisKind.Sparkle:
                dc.DrawGeometry(fill, null, Celebration.SparkleAt(p, size * 0.7));
                break;

            default:
                dc.DrawEllipse(fill, null, p, size * 0.32, size * 0.32);
                break;
        }
    }

    private static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B);

    private enum DebrisKind
    {
        File,
        Dot,
        Sparkle,
    }

    private sealed class Debris
    {
        public DebrisKind Kind { get; init; }

        public double StartAngle { get; init; }

        public double StartRadius { get; init; }

        public double Turns { get; init; }

        public double Size { get; init; }

        public double Spin { get; init; }

        public double Life { get; init; }

        public double Age { get; set; }

        public Color Color { get; init; }
    }

    private sealed class Spark
    {
        public double Angle { get; init; }

        public double Speed { get; set; }

        public double Distance { get; set; }

        public double Size { get; init; }

        public double Life { get; init; }

        public double Age { get; set; }

        public Color Color { get; init; }

        public bool Sparkle { get; init; }
    }

    private sealed class Wave
    {
        public double Life { get; init; }

        public double Strength { get; init; }

        public double Age { get; set; }
    }
}
