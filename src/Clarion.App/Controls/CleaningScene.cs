using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>
/// A ilustração animada do pop-up de limpeza: arquivos, pastas e restos voam em arco para dentro
/// da lixeira do Clarion, que balança a cada um que cai. Cada <see cref="Pulse"/> novo (uma
/// categoria concluída) solta brilhos. Quando <see cref="IsActive"/> volta a falso, a tampa fecha,
/// a lixeira some e o anel da marca se fecha com um check, a cena final.
/// </summary>
public sealed class CleaningScene : FrameworkElement
{
    // A cena é desenhada num quadro de 320 x 250 e escalada para o tamanho do controle.
    private const double SceneWidth = 320;
    private const double SceneHeight = 250;
    private const double BinX = 160;
    private const double BinBottom = 214;
    private const double BinHeight = 112;
    private const double BinTop = BinBottom - BinHeight;
    private const double BinTopHalf = 54;
    private const double BinBottomHalf = 43;

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color s_body = Color.FromRgb(0x16, 0x1A, 0x28);

    private static readonly Color[] s_items =
    [
        Color.FromRgb(0x2D, 0xD4, 0xBF),
        Color.FromRgb(0x8B, 0x5C, 0xF6),
        Color.FromRgb(0x38, 0xBD, 0xF8),
        Color.FromRgb(0xF4, 0x72, 0xB6),
        Color.FromRgb(0x94, 0xA3, 0xB8),
    ];

    private static readonly Color s_folder = Color.FromRgb(0xF5, 0x9E, 0x0B);

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(CleaningScene), new PropertyMetadata(false, OnIsActiveChanged));

    public static readonly DependencyProperty PulseProperty = DependencyProperty.Register(
        nameof(Pulse), typeof(int), typeof(CleaningScene), new PropertyMetadata(0, OnPulseChanged));

    private readonly List<Flyer> _flyers = [];
    private readonly List<Spark> _sparks = [];
    private readonly Random _random = new();
    private bool _running;
    private TimeSpan _last;
    private double _time;
    private double _spawnDebt;
    private double _wobble;      // balanço da lixeira quando algo cai
    private double _lidKick;     // tampa pulando
    private double _intro;       // 0 a 1, entrada da lixeira
    private double? _finishedAt; // momento em que a cena final começou
    private bool _finalBurst;

    public CleaningScene()
    {
        IsHitTestVisible = false;
        Unloaded += (_, _) => Stop();
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>Muda a cada categoria concluída.</summary>
    public int Pulse
    {
        get => (int)GetValue(PulseProperty);
        set => SetValue(PulseProperty, value);
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var scene = (CleaningScene)d;
        if ((bool)e.NewValue)
        {
            scene._finishedAt = null;
            scene._finalBurst = false;
            scene._intro = 0;
            scene._time = 0;
            scene.Start();
        }
        else
        {
            scene._finishedAt = scene._time;
            if (!scene._running)
            {
                scene.InvalidateVisual();
            }
        }
    }

    private static void OnPulseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var scene = (CleaningScene)d;
        if (scene._running && scene.IsActive)
        {
            scene.Sparkle(new Point(BinX, BinTop - 18), 12, 1.2);
            scene._lidKick = 1;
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
        _flyers.Clear();
        _sparks.Clear();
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
        _intro = Math.Min(1, _intro + (dt * 2.2));
        _wobble *= Math.Max(0, 1 - (dt * 5));
        _lidKick = Math.Max(0, _lidKick - (dt * 3));

        if (IsActive && _intro >= 1)
        {
            _spawnDebt += 3.2 * dt;
            while (_spawnDebt >= 1)
            {
                _spawnDebt--;
                Spawn();
            }
        }

        for (var i = _flyers.Count - 1; i >= 0; i--)
        {
            var flyer = _flyers[i];
            flyer.Age += dt;
            if (flyer.Age >= flyer.Life)
            {
                _flyers.RemoveAt(i);
                _wobble = Math.Min(1, _wobble + 0.55);
                _lidKick = Math.Max(_lidKick, 0.5);
                Sparkle(new Point(BinX + ((_random.NextDouble() - 0.5) * 50), BinTop - 4), 3, 0.6);
            }
        }

        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var spark = _sparks[i];
            spark.Age += dt;
            spark.VelocityY += 260 * dt;
            spark.X += spark.VelocityX * dt;
            spark.Y += spark.VelocityY * dt;
            if (spark.Age >= spark.Life)
            {
                _sparks.RemoveAt(i);
            }
        }

        if (_finishedAt is double finish)
        {
            if (!_finalBurst && _time - finish >= 0.95)
            {
                _finalBurst = true;
                Sparkle(new Point(BinX, 130), 26, 1.8);
            }

            if (_time - finish > 1.4 && _sparks.Count == 0)
            {
                // A cena final fica parada no check; não precisa redesenhar mais.
                CompositionTarget.Rendering -= OnFrame;
                _running = false;
                _flyers.Clear();
            }
        }

        InvalidateVisual();
    }

    private void Spawn()
    {
        var fromLeft = _random.NextDouble() < 0.5;
        var roll = _random.NextDouble();
        _flyers.Add(new Flyer
        {
            Kind = roll < 0.55 ? ItemKind.File : roll < 0.75 ? ItemKind.Folder : ItemKind.Scrap,
            StartX = fromLeft ? -20 - (_random.NextDouble() * 30) : SceneWidth + 20 + (_random.NextDouble() * 30),
            StartY = 30 + (_random.NextDouble() * 120),
            PeakY = -10 - (_random.NextDouble() * 40),
            EndX = BinX + ((_random.NextDouble() - 0.5) * 46),
            Life = 1.05 + (_random.NextDouble() * 0.5),
            Spin = (fromLeft ? 1 : -1) * (3 + (_random.NextDouble() * 5)),
            Size = 16 + (_random.NextDouble() * 8),
            Color = s_items[_random.Next(s_items.Length)],
        });
    }

    private void Sparkle(Point at, int count, double strength)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = -Math.PI / 2 + ((_random.NextDouble() - 0.5) * Math.PI * 1.4);
            var speed = (70 + (_random.NextDouble() * 120)) * strength;
            _sparks.Add(new Spark
            {
                X = at.X,
                Y = at.Y,
                VelocityX = Math.Cos(angle) * speed,
                VelocityY = Math.Sin(angle) * speed,
                Size = 3 + (_random.NextDouble() * 4),
                Life = 0.55 + (_random.NextDouble() * 0.5),
                Color = _random.NextDouble() < 0.45 ? s_teal : _random.NextDouble() < 0.6 ? s_violet : Colors.White,
                Star = _random.NextDouble() < 0.5,
            });
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var scale = Math.Min(ActualWidth / SceneWidth, ActualHeight / SceneHeight);
        drawingContext.PushTransform(new TranslateTransform((ActualWidth - (SceneWidth * scale)) / 2, (ActualHeight - (SceneHeight * scale)) / 2));
        drawingContext.PushTransform(new ScaleTransform(scale, scale));

        var finish = _finishedAt is double f ? _time - f : -1;
        if (!Animated && !IsActive)
        {
            finish = 2; // sem animações: mostra direto o check
        }

        DrawGlow(drawingContext, finish);

        // Saída da lixeira na cena final: a tampa fecha (0 a 0,3 s), depois ela encolhe e some.
        var binOut = finish < 0 ? 0 : Ease(Math.Clamp((finish - 0.3) / 0.4, 0, 1));
        var binIn = Animated ? Back(_intro) : 1;
        var binScale = binIn * (1 - binOut);
        if (binScale > 0.01)
        {
            DrawBin(drawingContext, binScale, finish);
        }

        if (finish < 0.5)
        {
            foreach (var flyer in _flyers)
            {
                DrawFlyer(drawingContext, flyer);
            }
        }

        if (finish >= 0.5)
        {
            DrawDone(drawingContext, finish - 0.5);
        }

        foreach (var spark in _sparks)
        {
            var fade = 1 - (spark.Age / spark.Life);
            var brush = Frozen(WithAlpha(spark.Color, fade));
            var p = new Point(spark.X, spark.Y);
            if (spark.Star)
            {
                drawingContext.DrawGeometry(brush, null, Celebration.SparkleAt(p, spark.Size));
            }
            else
            {
                drawingContext.DrawEllipse(brush, null, p, spark.Size / 2.4, spark.Size / 2.4);
            }
        }

        drawingContext.Pop();
        drawingContext.Pop();
    }

    private void DrawGlow(DrawingContext dc, double finish)
    {
        var boost = finish < 0 ? 0.08 * Math.Sin(_time * 3) : Math.Min(1, finish) * 0.25;
        var glow = new RadialGradientBrush(
        [
            new GradientStop(WithAlpha(s_teal, 0.30 + boost), 0),
            new GradientStop(WithAlpha(s_violet, 0.14), 0.6),
            new GradientStop(WithAlpha(s_violet, 0), 1),
        ]);
        glow.Freeze();
        dc.DrawEllipse(glow, null, new Point(BinX, 140), 150, 118);
    }

    private void DrawBin(DrawingContext dc, double scale, double finish)
    {
        // Balanço: uma rotação pequena que oscila e some
        var tilt = Math.Sin(_time * 22) * _wobble * 3.2;
        dc.PushTransform(new ScaleTransform(scale, scale, BinX, BinBottom));
        dc.PushTransform(new RotateTransform(tilt, BinX, BinBottom));

        // Sombra no chão
        dc.DrawEllipse(Frozen(WithAlpha(Colors.Black, 0.35)), null, new Point(BinX, BinBottom + 6), 58, 8);

        var outline = new LinearGradientBrush(s_teal, s_violet, new Point(0, 0), new Point(1, 1));
        outline.Freeze();
        var pen = new Pen(outline, 4.5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();

        // Corpo
        var body = new StreamGeometry();
        using (var ctx = body.Open())
        {
            ctx.BeginFigure(new Point(BinX - BinTopHalf, BinTop), true, true);
            ctx.LineTo(new Point(BinX + BinTopHalf, BinTop), true, true);
            ctx.LineTo(new Point(BinX + BinBottomHalf, BinBottom - 12), true, true);
            ctx.QuadraticBezierTo(new Point(BinX + BinBottomHalf - 1, BinBottom), new Point(BinX + BinBottomHalf - 12, BinBottom), true, true);
            ctx.LineTo(new Point(BinX - BinBottomHalf + 12, BinBottom), true, true);
            ctx.QuadraticBezierTo(new Point(BinX - BinBottomHalf + 1, BinBottom), new Point(BinX - BinBottomHalf, BinBottom - 12), true, true);
        }

        body.Freeze();
        dc.DrawGeometry(Frozen(s_body), pen, body);

        // Frisos e o brilho da marca no corpo
        var rib = new Pen(Frozen(WithAlpha(Colors.White, 0.08)), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        rib.Freeze();
        foreach (var offset in new[] { -26.0, 26.0 })
        {
            dc.DrawLine(rib, new Point(BinX + offset, BinTop + 20), new Point(BinX + (offset * 0.82), BinBottom - 18));
        }

        var mark = 13 + (Math.Sin(_time * 4) * 1.2);
        dc.DrawGeometry(outline, null, Celebration.SparkleAt(new Point(BinX, BinTop + 52), mark));

        // Tampa: articulada à esquerda, aberta enquanto limpa, pulando quando algo cai
        var open = finish < 0 ? 1 : 1 - Ease(Math.Clamp(finish / 0.3, 0, 1));
        var lidAngle = -(18 + (Math.Sin(_time * 6) * 2) + (_lidKick * 14)) * open * (Animated ? 1 : 0.6);
        var hinge = new Point(BinX - BinTopHalf - 6, BinTop - 5);
        dc.PushTransform(new RotateTransform(lidAngle, hinge.X, hinge.Y));
        var lid = new RectangleGeometry(new Rect(BinX - BinTopHalf - 8, BinTop - 15, (BinTopHalf * 2) + 16, 11), 5, 5);
        lid.Freeze();
        dc.DrawGeometry(Frozen(s_body), pen, lid);
        var handle = new RectangleGeometry(new Rect(BinX - 14, BinTop - 24, 28, 9), 4, 4);
        handle.Freeze();
        dc.DrawGeometry(null, pen, handle);
        dc.Pop();

        dc.Pop();
        dc.Pop();
    }

    private static void DrawFlyer(DrawingContext dc, Flyer flyer)
    {
        var t = flyer.Age / flyer.Life;

        // Arco: sobe até o pico e cai na boca da lixeira
        var x = flyer.StartX + ((flyer.EndX - flyer.StartX) * Ease(t));
        var y = Bezier(flyer.StartY, flyer.PeakY, BinTop + 6, t);
        var scale = 1 - (0.45 * t * t);
        var alpha = Math.Min(1, t / 0.08) * (t > 0.9 ? (1 - t) / 0.1 : 1);
        var size = flyer.Size * scale;

        dc.PushTransform(new RotateTransform(flyer.Spin * flyer.Age * 57.3 * 0.4, x, y));
        switch (flyer.Kind)
        {
            case ItemKind.File:
            {
                var w = size * 0.78;
                var h = size;
                var fold = w * 0.36;
                var l = x - (w / 2);
                var top = y - (h / 2);
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    ctx.BeginFigure(new Point(l, top), true, true);
                    ctx.LineTo(new Point(l + w - fold, top), false, true);
                    ctx.LineTo(new Point(l + w, top + fold), false, true);
                    ctx.LineTo(new Point(l + w, top + h), false, true);
                    ctx.LineTo(new Point(l, top + h), false, true);
                }

                geometry.Freeze();
                dc.DrawGeometry(Frozen(WithAlpha(flyer.Color, alpha)), null, geometry);
                var lines = new Pen(Frozen(WithAlpha(Colors.White, alpha * 0.6)), Math.Max(0.8, size * 0.07));
                lines.Freeze();
                dc.DrawLine(lines, new Point(l + (w * 0.2), top + (h * 0.5)), new Point(l + (w * 0.8), top + (h * 0.5)));
                dc.DrawLine(lines, new Point(l + (w * 0.2), top + (h * 0.68)), new Point(l + (w * 0.62), top + (h * 0.68)));
                break;
            }

            case ItemKind.Folder:
            {
                var w = size * 1.05;
                var h = size * 0.75;
                var l = x - (w / 2);
                var top = y - (h / 2);
                var tab = new RectangleGeometry(new Rect(l, top - (h * 0.16), w * 0.42, h * 0.3), 2, 2);
                tab.Freeze();
                var body = new RectangleGeometry(new Rect(l, top, w, h), 3, 3);
                body.Freeze();
                var fill = Frozen(WithAlpha(s_folder, alpha));
                dc.DrawGeometry(fill, null, tab);
                dc.DrawGeometry(fill, null, body);
                break;
            }

            default:
            {
                // Um papel amassado: um polígono irregular
                var r = size * 0.42;
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    for (var i = 0; i < 7; i++)
                    {
                        var a = i * Math.PI * 2 / 7;
                        var rr = r * (i % 2 == 0 ? 1 : 0.72);
                        var p = new Point(x + (Math.Cos(a) * rr), y + (Math.Sin(a) * rr));
                        if (i == 0)
                        {
                            ctx.BeginFigure(p, true, true);
                        }
                        else
                        {
                            ctx.LineTo(p, false, true);
                        }
                    }
                }

                geometry.Freeze();
                dc.DrawGeometry(Frozen(WithAlpha(Color.FromRgb(0xCB, 0xD5, 0xE1), alpha)), null, geometry);
                break;
            }
        }

        dc.Pop();
    }

    // O anel da logo se fecha e um check aparece no meio.
    private static void DrawDone(DrawingContext dc, double t)
    {
        var center = new Point(BinX, 130);
        const double radius = 62;
        var ring = Ease(Math.Clamp(t / 0.6, 0, 1));
        var pop = 1 + (0.08 * Math.Sin(Math.Clamp(t / 0.5, 0, 1) * Math.PI));

        var gradient = new LinearGradientBrush(s_teal, s_violet, new Point(0, 0), new Point(1, 1));
        gradient.Freeze();
        var pen = new Pen(gradient, 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();

        dc.PushTransform(new ScaleTransform(pop, pop, center.X, center.Y));
        var disc = Frozen(WithAlpha(s_teal, 0.12 * ring));
        dc.DrawEllipse(disc, null, center, radius, radius);

        var sweep = ring * ((Math.PI * 2) - 0.7);
        if (sweep > 0.01)
        {
            var a0 = -Math.PI / 2 + 0.35;
            var a1 = a0 + sweep;
            var arc = new StreamGeometry();
            using (var ctx = arc.Open())
            {
                ctx.BeginFigure(new Point(center.X + (Math.Cos(a0) * radius), center.Y + (Math.Sin(a0) * radius)), false, false);
                ctx.ArcTo(
                    new Point(center.X + (Math.Cos(a1) * radius), center.Y + (Math.Sin(a1) * radius)),
                    new Size(radius, radius), 0, sweep > Math.PI, SweepDirection.Clockwise, true, false);
            }

            arc.Freeze();
            dc.DrawGeometry(null, pen, arc);
        }

        // Check desenhado em dois traços
        var check = Math.Clamp((t - 0.35) / 0.4, 0, 1);
        if (check > 0)
        {
            var white = new Pen(Frozen(Colors.White), 11) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            white.Freeze();
            var p0 = new Point(center.X - 24, center.Y + 2);
            var p1 = new Point(center.X - 7, center.Y + 19);
            var p2 = new Point(center.X + 27, center.Y - 17);
            var first = Math.Min(1, check / 0.4);
            dc.DrawLine(white, p0, Lerp(p0, p1, Ease(first)));
            if (check > 0.4)
            {
                dc.DrawLine(white, p1, Lerp(p1, p2, Ease((check - 0.4) / 0.6)));
            }
        }

        dc.Pop();
    }

    private static Point Lerp(Point a, Point b, double t) => new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));

    private static double Bezier(double a, double b, double c, double t) =>
        ((1 - t) * (1 - t) * a) + (2 * (1 - t) * t * b) + (t * t * c);

    private static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);

    private static double Back(double t)
    {
        t = Math.Clamp(t, 0, 1);
        const double c1 = 1.70158;
        const double c3 = c1 + 1;
        return 1 + (c3 * Math.Pow(t - 1, 3)) + (c1 * Math.Pow(t - 1, 2));
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B);

    private enum ItemKind
    {
        File,
        Folder,
        Scrap,
    }

    private sealed class Flyer
    {
        public ItemKind Kind { get; init; }

        public double StartX { get; init; }

        public double StartY { get; init; }

        public double PeakY { get; init; }

        public double EndX { get; init; }

        public double Life { get; init; }

        public double Spin { get; init; }

        public double Size { get; init; }

        public double Age { get; set; }

        public Color Color { get; init; }
    }

    private sealed class Spark
    {
        public double X { get; set; }

        public double Y { get; set; }

        public double VelocityX { get; init; }

        public double VelocityY { get; set; }

        public double Size { get; init; }

        public double Life { get; init; }

        public double Age { get; set; }

        public Color Color { get; init; }

        public bool Star { get; init; }
    }
}
