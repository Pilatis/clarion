using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

public enum MascotMood
{
    /// <summary>Procurando: varre o chão com a lupa e acompanha com os olhos.</summary>
    Searching,

    /// <summary>Feliz: olhos em arco, pulinhos e a antena brilhando.</summary>
    Happy,
}

/// <summary>
/// O Clari, mascote do Clarion: um robozinho redondo com o gradiente da marca, um visor no
/// rosto e o brilho de quatro pontas da logo na antena. Desenhado em código, sem imagens,
/// num quadro de 200 x 200 que se ajusta ao tamanho do controle. Só anima enquanto está
/// visível, e fica parado se o Windows estiver com as animações desligadas.
/// </summary>
public sealed class Mascot : FrameworkElement
{
    private const double Size = 200;

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color s_visor = Color.FromRgb(0x0B, 0x0E, 0x16);
    private static readonly Color s_cheek = Color.FromRgb(0xF4, 0x72, 0xB6);

    public static readonly DependencyProperty MoodProperty = DependencyProperty.Register(
        nameof(Mood), typeof(MascotMood), typeof(Mascot),
        new FrameworkPropertyMetadata(MascotMood.Searching, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly List<Bubble> _bubbles = [];
    private readonly Random _random = new();
    private bool _running;
    private TimeSpan _last;
    private double _time;
    private double _nextBlink = 2.4;
    private double _nextBubble = 0.8;

    public Mascot()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => UpdateRunning();
        Loaded += (_, _) => UpdateRunning();
        Unloaded += (_, _) => SetRunning(false);
    }

    public MascotMood Mood
    {
        get => (MascotMood)GetValue(MoodProperty);
        set => SetValue(MoodProperty, value);
    }

    private void UpdateRunning() => SetRunning(IsVisible && IsLoaded && SystemParameters.ClientAreaAnimation);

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
            _bubbles.Clear();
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

        if (Mood == MascotMood.Searching && _time >= _nextBubble)
        {
            // Algo "encontrado" sobe da lupa
            _nextBubble = _time + 0.6 + (_random.NextDouble() * 0.9);
            var lens = LensCenter();
            _bubbles.Add(new Bubble
            {
                X = lens.X + ((_random.NextDouble() - 0.5) * 14),
                Y = lens.Y - 6,
                Drift = (_random.NextDouble() - 0.5) * 30,
                Life = 1 + (_random.NextDouble() * 0.6),
                Star = _random.NextDouble() < 0.5,
                Color = _random.NextDouble() < 0.5 ? s_teal : s_violet,
            });
        }

        for (var i = _bubbles.Count - 1; i >= 0; i--)
        {
            _bubbles[i].Age += dt;
            if (_bubbles[i].Age >= _bubbles[i].Life)
            {
                _bubbles.RemoveAt(i);
            }
        }

        if (_time > _nextBlink + 0.14)
        {
            _nextBlink = _time + 2.2 + (_random.NextDouble() * 2.6);
        }

        InvalidateVisual();
    }

    // Para onde a lupa está apontando: de -1 (esquerda) a 1 (direita)
    private double Look => Mood == MascotMood.Searching ? Math.Sin(_time * 1.5) : 0;

    private double Bob => Mood == MascotMood.Happy
        ? -Math.Abs(Math.Sin(_time * 3.2)) * 9
        : Math.Sin(_time * 2.2) * 4;

    private Point LensCenter() => new(100 + (Look * 56), 168 + (Math.Cos(_time * 3) * 3) + (Bob * 0.3));

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var scale = Math.Min(ActualWidth, ActualHeight) / Size;
        drawingContext.PushTransform(new TranslateTransform((ActualWidth - (Size * scale)) / 2, (ActualHeight - (Size * scale)) / 2));
        drawingContext.PushTransform(new ScaleTransform(scale, scale));

        var bob = Bob;
        var look = Look;

        // Sombra no chão: menor quando ele sobe
        var shadow = 1 + (bob / 40);
        drawingContext.DrawEllipse(Frozen(WithAlpha(Colors.Black, 0.32)), null, new Point(100, 188), 46 * shadow, 7 * shadow);

        drawingContext.PushTransform(new TranslateTransform(0, bob));
        drawingContext.PushTransform(new RotateTransform(look * 4, 100, 150));
        DrawAntenna(drawingContext);
        DrawBody(drawingContext);
        DrawFace(drawingContext, look);
        drawingContext.Pop();
        drawingContext.Pop();

        if (Mood == MascotMood.Searching)
        {
            DrawMagnifier(drawingContext, bob);
        }
        else
        {
            DrawWave(drawingContext, bob);
        }

        foreach (var bubble in _bubbles)
        {
            var t = bubble.Age / bubble.Life;
            var p = new Point(bubble.X + (bubble.Drift * t), bubble.Y - (46 * t));
            var brush = Frozen(WithAlpha(bubble.Color, (1 - t) * 0.95));
            if (bubble.Star)
            {
                drawingContext.DrawGeometry(brush, null, Celebration.SparkleAt(p, 6 * (1 - (t * 0.4))));
            }
            else
            {
                drawingContext.DrawEllipse(brush, null, p, 2.6, 2.6);
            }
        }

        drawingContext.Pop();
        drawingContext.Pop();
    }

    private void DrawAntenna(DrawingContext dc)
    {
        var stem = new Pen(Frozen(WithAlpha(Color.FromRgb(0xC4, 0xC9, 0xD6), 0.9)), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stem.Freeze();
        dc.DrawLine(stem, new Point(100, 52), new Point(100, 34));

        var twinkle = Mood == MascotMood.Happy ? 1.25 + (Math.Sin(_time * 8) * 0.15) : 1 + (Math.Sin(_time * 4) * 0.12);
        var glow = new RadialGradientBrush(WithAlpha(s_teal, 0.55), WithAlpha(s_teal, 0));
        glow.Freeze();
        dc.DrawEllipse(glow, null, new Point(100, 26), 18 * twinkle, 18 * twinkle);
        dc.PushTransform(new RotateTransform(Math.Sin(_time * 1.4) * 12, 100, 26));
        dc.DrawGeometry(Frozen(Colors.White), null, Celebration.SparkleAt(new Point(100, 26), 11 * twinkle));
        dc.Pop();
    }

    private static void DrawBody(DrawingContext dc)
    {
        var fill = new LinearGradientBrush(s_teal, s_violet, new Point(0.15, 0), new Point(0.85, 1));
        fill.Freeze();
        var body = new RectangleGeometry(new Rect(40, 50, 120, 116), 54, 52);
        body.Freeze();
        dc.DrawGeometry(fill, null, body);

        // Brilho de cima, para dar volume
        var shine = new RadialGradientBrush(WithAlpha(Colors.White, 0.38), WithAlpha(Colors.White, 0))
        {
            Center = new Point(0.3, 0.2),
            GradientOrigin = new Point(0.3, 0.2),
            RadiusX = 0.6,
            RadiusY = 0.6,
        };
        shine.Freeze();
        dc.DrawGeometry(shine, null, body);

        // Bracinho esquerdo, parado
        var arm = new Pen(fill, 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        arm.Freeze();
        dc.DrawLine(arm, new Point(46, 124), new Point(30, 142));
        dc.DrawEllipse(fill, null, new Point(29, 143), 8, 8);
    }

    private void DrawFace(DrawingContext dc, double look)
    {
        var visor = new RectangleGeometry(new Rect(56, 76, 88, 54), 26, 26);
        visor.Freeze();
        dc.DrawGeometry(Frozen(s_visor), null, visor);

        // Bochechas
        var cheek = Frozen(WithAlpha(s_cheek, 0.45));
        dc.DrawEllipse(cheek, null, new Point(52, 132), 8, 5);
        dc.DrawEllipse(cheek, null, new Point(148, 132), 8, 5);

        var eyeShift = look * 7;
        var eyeY = 99.0;
        if (Mood == MascotMood.Happy)
        {
            // Olhos fechados de alegria: dois arcos
            var happy = new Pen(Frozen(Colors.White), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            happy.Freeze();
            foreach (var x in new[] { 82.0, 118.0 })
            {
                var arc = new StreamGeometry();
                using (var ctx = arc.Open())
                {
                    ctx.BeginFigure(new Point(x - 8, eyeY + 3), false, false);
                    ctx.QuadraticBezierTo(new Point(x, eyeY - 9), new Point(x + 8, eyeY + 3), true, false);
                }

                arc.Freeze();
                dc.DrawGeometry(null, happy, arc);
            }
        }
        else
        {
            var blinking = _time >= _nextBlink && _time <= _nextBlink + 0.14;
            var height = blinking ? 3 : 20;
            var eye = Frozen(Colors.White);
            foreach (var x in new[] { 82.0, 118.0 })
            {
                var rect = new Rect(x - 6 + eyeShift, eyeY - (height / 2), 12, height);
                dc.DrawRoundedRectangle(eye, null, rect, 6, Math.Min(6, height / 2));
                if (!blinking)
                {
                    dc.DrawEllipse(Frozen(WithAlpha(s_teal, 0.9)), null, new Point(x + eyeShift + 1.5, eyeY - 4), 2.2, 2.2);
                }
            }
        }

        // Boca: um sorrisinho
        var mouth = new Pen(Frozen(WithAlpha(s_teal, 0.95)), 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        mouth.Freeze();
        var smile = new StreamGeometry();
        var open = Mood == MascotMood.Happy ? 7 : 4;
        using (var ctx = smile.Open())
        {
            ctx.BeginFigure(new Point(93 + (eyeShift * 0.6), 117), false, false);
            ctx.QuadraticBezierTo(new Point(100 + (eyeShift * 0.6), 117 + open), new Point(107 + (eyeShift * 0.6), 117), true, false);
        }

        smile.Freeze();
        dc.DrawGeometry(null, mouth, smile);
    }

    private void DrawMagnifier(DrawingContext dc, double bob)
    {
        var lens = LensCenter();
        var shoulder = new Point(150, 122 + bob);

        var armBrush = new LinearGradientBrush(s_teal, s_violet, 45);
        armBrush.Freeze();
        var arm = new Pen(armBrush, 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        arm.Freeze();
        var hand = new Point(lens.X + 14, lens.Y - 14);
        dc.DrawLine(arm, shoulder, hand);
        dc.DrawEllipse(armBrush, null, hand, 7, 7);

        var handle = new Pen(Frozen(Color.FromRgb(0x47, 0x4F, 0x66)), 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        handle.Freeze();
        dc.DrawLine(handle, hand, new Point(lens.X + 9, lens.Y - 9));

        // Lente: vidro com brilho e aro
        var glass = new RadialGradientBrush(WithAlpha(s_teal, 0.35), WithAlpha(s_teal, 0.12));
        glass.Freeze();
        var rim = new Pen(Frozen(Color.FromRgb(0xE7, 0xEA, 0xF2)), 4.5);
        rim.Freeze();
        dc.DrawEllipse(glass, rim, lens, 15, 15);
        var glint = new Pen(Frozen(WithAlpha(Colors.White, 0.8)), 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        glint.Freeze();
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            ctx.BeginFigure(new Point(lens.X - 9, lens.Y - 2), false, false);
            ctx.ArcTo(new Point(lens.X - 2, lens.Y - 9), new Size(9, 9), 0, false, SweepDirection.Clockwise, true, false);
        }

        arc.Freeze();
        dc.DrawGeometry(null, glint, arc);
    }

    // Feliz: o braço direito acena
    private void DrawWave(DrawingContext dc, double bob)
    {
        var brush = new LinearGradientBrush(s_teal, s_violet, 45);
        brush.Freeze();
        var arm = new Pen(brush, 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        arm.Freeze();
        var swing = Math.Sin(_time * 7) * 7;
        dc.DrawLine(arm, new Point(152, 118 + bob), new Point(172 + swing, 94 + bob));
        dc.DrawEllipse(brush, null, new Point(173 + swing, 92 + bob), 8, 8);
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B);

    private sealed class Bubble
    {
        public double X { get; init; }

        public double Y { get; init; }

        public double Drift { get; init; }

        public double Life { get; init; }

        public double Age { get; set; }

        public bool Star { get; init; }

        public Color Color { get; init; }
    }
}
