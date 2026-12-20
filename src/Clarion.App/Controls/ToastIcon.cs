using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>O desenho que aparece no aviso, de acordo com a ação feita.</summary>
public enum ToastGlyph
{
    Done,
    Warning,
    Trash,
    Memory,
    Power,
    Shield,
}

/// <summary>
/// Ícone animado dos avisos: um anel com as cores da marca se fecha, o desenho da ação entra
/// (o check se desenha, a tampa da lixeira fecha, a onda passa pelo chip, o botão liga) e
/// solta uns brilhos. Toca uma vez a cada <see cref="Play"/> e para, sem gastar CPU parado.
/// </summary>
public sealed class ToastIcon : FrameworkElement
{
    private const double Size = 34;
    private const double Duration = 1.3;

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(ToastGlyph), typeof(ToastIcon), new FrameworkPropertyMetadata(ToastGlyph.Done, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color s_amber = Color.FromRgb(0xFB, 0xBF, 0x24);

    private double _t = Duration;
    private TimeSpan _last;
    private bool _running;

    public ToastIcon()
    {
        Width = Height = Size;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                Stop();
            }
        };
    }

    public ToastGlyph Glyph
    {
        get => (ToastGlyph)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>Começa a animação do zero.</summary>
    public void Play()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            _t = Duration;
            InvalidateVisual();
            return;
        }

        _t = 0;
        _last = TimeSpan.Zero;
        if (!_running)
        {
            _running = true;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void Stop()
    {
        if (_running)
        {
            _running = false;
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

        _t += _last == TimeSpan.Zero ? 0 : Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        if (_t >= Duration)
        {
            _t = Duration;
            Stop();
        }

        InvalidateVisual();
    }

    private static double Phase(double t, double start, double end) => Math.Clamp((t - start) / (end - start), 0, 1);

    private static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);

    private static double Back(double t)
    {
        const double c = 1.9;
        return 1 + ((c + 1) * Math.Pow(t - 1, 3)) + (c * Math.Pow(t - 1, 2));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        Draw(drawingContext);
    }

    private void Draw(DrawingContext dc)
    {
        var warning = Glyph == ToastGlyph.Warning;
        var main = warning ? s_amber : s_teal;
        var c = new Point(Size / 2, Size / 2);
        var t = _t;

        // Pulo de entrada com um balanço (no aviso, uma tremidinha)
        var pop = Back(Phase(t, 0, 0.45));
        var shake = warning ? Math.Sin(t * 40) * 2.2 * (1 - Phase(t, 0.45, 0.9)) * Phase(t, 0.4, 0.45) : 0;
        dc.PushTransform(new TranslateTransform(shake, 0));
        dc.PushTransform(new ScaleTransform(Math.Max(0.01, pop), Math.Max(0.01, pop), c.X, c.Y));

        // Brilho e fundo
        var glow = new RadialGradientBrush(WithAlpha(main, 0.38), WithAlpha(main, 0));
        glow.Freeze();
        var pulse = 1 + (Math.Sin(Phase(t, 0.3, Duration) * Math.PI) * 0.25);
        dc.DrawEllipse(glow, null, c, 19 * pulse, 19 * pulse);
        dc.DrawEllipse(Frozen(WithAlpha(main, 0.16)), null, c, 15, 15);

        // Anel que se fecha
        var ring = EaseOut(Phase(t, 0.05, 0.55));
        Brush ringBrush = warning
            ? Frozen(s_amber)
            : Frozen(new LinearGradientBrush(s_teal, s_violet, 45));
        DrawArc(dc, new Pen(ringBrush, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, c, 15, ring);

        var draw = EaseOut(Phase(t, 0.35, 0.85));
        var white = Frozen(Colors.White);
        var stroke = new Pen(white, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        stroke.Freeze();
        switch (Glyph)
        {
            case ToastGlyph.Done:
                DrawPartial(dc, stroke, draw, new Point(11, 17.5), new Point(15.2, 21.6), new Point(23.5, 12.8));
                break;
            case ToastGlyph.Warning:
            {
                var drop = Back(Phase(t, 0.3, 0.7));
                dc.PushTransform(new TranslateTransform(0, (1 - drop) * -8));
                dc.DrawLine(stroke, new Point(17, 10.5), new Point(17, 18.5));
                dc.Pop();
                dc.DrawEllipse(white, null, new Point(17, 23.2), 1.6 * Phase(t, 0.6, 0.75), 1.6 * Phase(t, 0.6, 0.75));
                break;
            }

            case ToastGlyph.Trash:
            {
                // Um papelzinho cai e a tampa fecha
                var fall = Phase(t, 0.2, 0.55);
                if (fall < 1)
                {
                    dc.DrawRectangle(Frozen(WithAlpha(s_violet, 1 - fall)), null, new Rect(15.2, 4 + (fall * 12), 3.6, 3.6));
                }

                var body = new StreamGeometry();
                using (var ctx = body.Open())
                {
                    ctx.BeginFigure(new Point(11.8, 14.5), false, false);
                    ctx.LineTo(new Point(13, 24.5), true, true);
                    ctx.LineTo(new Point(21, 24.5), true, true);
                    ctx.LineTo(new Point(22.2, 14.5), true, true);
                }

                body.Freeze();
                dc.DrawGeometry(null, stroke, body);
                var lid = (1 - Back(Phase(t, 0.5, 0.85))) * -38;
                dc.PushTransform(new RotateTransform(lid, 11, 12));
                dc.DrawLine(stroke, new Point(10.5, 12), new Point(23.5, 12));
                dc.DrawLine(stroke, new Point(15.5, 9.8), new Point(18.5, 9.8));
                dc.Pop();
                break;
            }

            case ToastGlyph.Memory:
            {
                var chip = new Rect(11, 11, 12, 12);
                dc.DrawRoundedRectangle(null, stroke, chip, 2.5, 2.5);
                var thin = new Pen(white, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                thin.Freeze();
                for (var i = 0; i < 3; i++)
                {
                    var v = 13.5 + (i * 3.5);
                    dc.DrawLine(thin, new Point(v, 8), new Point(v, 9.6));
                    dc.DrawLine(thin, new Point(v, 24.4), new Point(v, 26));
                }

                // Uma onda de luz atravessa o chip
                var sweep = Phase(t, 0.4, 1.0);
                if (sweep is > 0 and < 1)
                {
                    var x = 11 + (sweep * 12);
                    dc.PushClip(new RectangleGeometry(chip, 2.5, 2.5));
                    dc.DrawRectangle(Frozen(WithAlpha(s_teal, 0.85 * Math.Sin(sweep * Math.PI))), null, new Rect(x - 2, 11, 4, 12));
                    dc.Pop();
                }

                break;
            }

            case ToastGlyph.Power:
            {
                // O símbolo de ligar se desenha e acende
                DrawArc(dc, stroke, c, 7, draw * 0.82, startDegrees: -60);
                dc.DrawLine(stroke, new Point(17, 9.5), new Point(17, 9.5 + (7.5 * Phase(t, 0.3, 0.55))));
                break;
            }

            case ToastGlyph.Shield:
            {
                var shield = new StreamGeometry();
                using (var ctx = shield.Open())
                {
                    ctx.BeginFigure(new Point(17, 8.5), false, false);
                    ctx.LineTo(new Point(24, 11.5), true, true);
                    ctx.QuadraticBezierTo(new Point(24, 22), new Point(17, 26), true, true);
                    ctx.QuadraticBezierTo(new Point(10, 22), new Point(10, 11.5), true, true);
                    ctx.LineTo(new Point(17, 8.5), true, true);
                }

                shield.Freeze();
                dc.PushOpacity(Phase(t, 0.2, 0.45));
                dc.DrawGeometry(null, stroke, shield);
                dc.Pop();
                DrawPartial(dc, stroke, EaseOut(Phase(t, 0.5, 0.9)), new Point(13.8, 17), new Point(16.2, 19.4), new Point(20.4, 14.6));
                break;
            }
        }

        dc.Pop();
        dc.Pop();

        // Brilhos que saem quando termina
        var burst = Phase(t, 0.65, Duration);
        if (burst is > 0 and < 1 && !warning)
        {
            for (var i = 0; i < 4; i++)
            {
                var angle = (-Math.PI / 4) + (i * Math.PI / 2) + 0.3;
                var r = 14 + (EaseOut(burst) * 8);
                var at = new Point(c.X + (Math.Cos(angle) * r), c.Y + (Math.Sin(angle) * r));
                dc.DrawGeometry(Frozen(WithAlpha(i % 2 == 0 ? s_teal : s_violet, 1 - burst)), null, Celebration.SparkleAt(at, 3.5 * (1 - (burst * 0.5))));
            }
        }
    }

    private static void DrawArc(DrawingContext dc, Pen pen, Point c, double r, double fraction, double startDegrees = -90)
    {
        if (fraction <= 0)
        {
            return;
        }

        if (fraction >= 1 && startDegrees == -90)
        {
            dc.DrawEllipse(null, pen, c, r, r);
            return;
        }

        var start = startDegrees * Math.PI / 180;
        var sweep = fraction * 2 * Math.PI;
        var from = new Point(c.X + (Math.Cos(start) * r), c.Y + (Math.Sin(start) * r));
        var to = new Point(c.X + (Math.Cos(start + sweep) * r), c.Y + (Math.Sin(start + sweep) * r));
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            ctx.BeginFigure(from, false, false);
            ctx.ArcTo(to, new Size(r, r), 0, sweep > Math.PI, SweepDirection.Clockwise, true, false);
        }

        arc.Freeze();
        dc.DrawGeometry(null, pen, arc);
    }

    /// <summary>Desenha só a fração <paramref name="fraction"/> de uma linha de pontos (o traço "se escrevendo").</summary>
    private static void DrawPartial(DrawingContext dc, Pen pen, double fraction, params Point[] points)
    {
        if (fraction <= 0)
        {
            return;
        }

        double total = 0;
        for (var i = 1; i < points.Length; i++)
        {
            total += (points[i] - points[i - 1]).Length;
        }

        var left = total * fraction;
        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(points[0], false, false);
            for (var i = 1; i < points.Length && left > 0; i++)
            {
                var segment = points[i] - points[i - 1];
                var length = segment.Length;
                var take = Math.Min(1, left / length);
                ctx.LineTo(points[i - 1] + (segment * take), true, true);
                left -= length;
            }
        }

        line.Freeze();
        dc.DrawGeometry(null, pen, line);
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static SolidColorBrush Frozen(Color color) => Frozen(new SolidColorBrush(color));

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B);
}
