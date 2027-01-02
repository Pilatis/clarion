using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>As versões da Clari. Cada uma tem pose, olhos, boca e efeitos próprios.</summary>
public enum MascotMood
{
    /// <summary>Procurando: varre o chão com a lupa e acompanha com os olhos.</summary>
    Searching,

    /// <summary>Feliz: olhos em arco, pulinhos e um aceno.</summary>
    Happy,

    /// <summary>Varrendo: empurra uma vassoura de um lado para o outro, levantando poeira.</summary>
    Sweeping,

    /// <summary>Comemorando: pula com os braços para cima, olhos de estrela e brilhos em volta.</summary>
    Celebrating,

    /// <summary>Preocupada: sobrancelhas tortas, gota de suor e um tremidinho (memória alta, disco cheio).</summary>
    Worried,

    /// <summary>Dormindo: olhos fechados, respiração lenta e zzz subindo (nada para fazer).</summary>
    Sleeping,

    /// <summary>Apontando: estica um braço na direção de <see cref="Mascot.PointAngle"/> e olha para lá.</summary>
    Pointing,

    /// <summary>De guarda: segura um escudo com um check (proteção em dia).</summary>
    Guarding,
}

/// <summary>
/// A Clari, mascote e rosto do Clarion: uma robozinha redonda com o gradiente da marca, um visor
/// no rosto e o brilho de quatro pontas da logo na antena. Desenhada em código, sem imagens, num
/// quadro de 200 x 200 que se ajusta ao tamanho do controle. Só anima enquanto está visível, e fica
/// parada se o Windows estiver com as animações desligadas.
/// </summary>
public sealed class Mascot : FrameworkElement
{
    private const double Size = 200;

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color s_visor = Color.FromRgb(0x0B, 0x0E, 0x16);
    private static readonly Color s_cheek = Color.FromRgb(0xF4, 0x72, 0xB6);
    private static readonly Color s_amber = Color.FromRgb(0xF5, 0x9E, 0x0B);
    private static readonly Color s_dust = Color.FromRgb(0x94, 0xA3, 0xB8);
    private static readonly Color s_drop = Color.FromRgb(0x7D, 0xD3, 0xFC);

    // Braços e mãos usam o mesmo degradê do corpo, preso às coordenadas dele, para a cor bater
    private static readonly Brush s_limbBrush = Frozen(new LinearGradientBrush(s_teal, s_violet, new Point(52, 50), new Point(148, 166))
    {
        MappingMode = BrushMappingMode.Absolute,
    });

    private static readonly Brush s_outlineBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0x0B, 0x0E, 0x16)));
    private static readonly Brush s_handShine = Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)));

    private static readonly Pen s_limbPen = FrozenPen(s_limbBrush, 10);
    private static readonly Pen s_limbOutline = FrozenPen(s_outlineBrush, 13);

    public static readonly DependencyProperty MoodProperty = DependencyProperty.Register(
        nameof(Mood), typeof(MascotMood), typeof(Mascot),
        new FrameworkPropertyMetadata(MascotMood.Happy, FrameworkPropertyMetadataOptions.AffectsRender, OnMoodChanged));

    public static readonly DependencyProperty PointAngleProperty = DependencyProperty.Register(
        nameof(PointAngle), typeof(double), typeof(Mascot), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsTalkingProperty = DependencyProperty.Register(
        nameof(IsTalking), typeof(bool), typeof(Mascot), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly List<Particle> _particles = [];
    private readonly Random _random = new();
    private bool _running;
    private TimeSpan _last;
    private double _time;
    private double _nextBlink = 2.4;
    private double _nextParticle = 0.6;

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

    /// <summary>Para onde apontar no modo <see cref="MascotMood.Pointing"/>, em graus (0 = direita, 90 = baixo).</summary>
    public double PointAngle
    {
        get => (double)GetValue(PointAngleProperty);
        set => SetValue(PointAngleProperty, value);
    }

    /// <summary>Enquanto verdadeiro, a boca mexe como se ela estivesse falando.</summary>
    public bool IsTalking
    {
        get => (bool)GetValue(IsTalkingProperty);
        set => SetValue(IsTalkingProperty, value);
    }

    /// <summary>Solta um punhado de brilhos (usado quando ela chega num lugar novo).</summary>
    public void Burst() => Confetti(12);

    private static void OnMoodChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var mascot = (Mascot)d;
        mascot._particles.Clear();
        mascot._nextParticle = mascot._time + 0.1;
        if ((MascotMood)e.NewValue == MascotMood.Celebrating)
        {
            mascot.Confetti(22);
        }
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
            _particles.Clear();
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        // Ela fica na tela o tempo todo: uns 30 quadros por segundo bastam e gastam metade do processador.
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now - _last < TimeSpan.FromMilliseconds(30))
        {
            return;
        }

        var dt = _last == TimeSpan.Zero ? 0 : Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        _time += dt;

        if (_time >= _nextParticle)
        {
            SpawnForMood();
        }

        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            p.X += p.VelocityX * dt;
            p.Y += p.VelocityY * dt;
            p.VelocityY += p.Gravity * dt;
            if (p.Age >= p.Life)
            {
                _particles.RemoveAt(i);
            }
        }

        if (_time > _nextBlink + 0.14)
        {
            _nextBlink = _time + 2.2 + (_random.NextDouble() * 2.6);
        }

        InvalidateVisual();
    }

    private void SpawnForMood()
    {
        switch (Mood)
        {
            case MascotMood.Searching:
            {
                // Algo "encontrado" sobe da lupa
                _nextParticle = _time + 0.6 + (_random.NextDouble() * 0.9);
                var lens = LensCenter();
                Add(ParticleKind.Star, lens.X + Spread(14), lens.Y - 6, Spread(30), -46, 0, 1.2, RandomBrand());
                break;
            }

            case MascotMood.Sweeping:
            {
                // Poeira saindo da vassoura
                _nextParticle = _time + 0.12;
                var broom = BroomTip();
                var direction = Math.Cos(_time * 4) > 0 ? 1 : -1;
                Add(ParticleKind.Dust, broom.X + Spread(10), broom.Y - 4, direction * (20 + (_random.NextDouble() * 40)), -20 - (_random.NextDouble() * 30), 30, 0.7, s_dust);
                break;
            }

            case MascotMood.Celebrating:
                _nextParticle = _time + 0.35;
                Confetti(2);
                break;

            case MascotMood.Worried:
                _nextParticle = _time + 1.6;
                Add(ParticleKind.Drop, 150, 60, 6, 10, 70, 1.1, s_drop);
                break;

            case MascotMood.Sleeping:
                _nextParticle = _time + 1.3;
                Add(ParticleKind.Z, 140, 46, 12, -22, 0, 2.4, Color.FromRgb(0xC4, 0xC9, 0xD6));
                break;

            default:
                _nextParticle = _time + 1;
                break;
        }
    }

    private void Confetti(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = -Math.PI / 2 + Spread(2.6);
            var speed = 90 + (_random.NextDouble() * 110);
            Add(_random.NextDouble() < 0.5 ? ParticleKind.Star : ParticleKind.Dot, 100 + Spread(40), 70,
                Math.Cos(angle) * speed, Math.Sin(angle) * speed, 220, 1.1 + (_random.NextDouble() * 0.5),
                _random.NextDouble() < 0.3 ? s_amber : RandomBrand());
        }
    }

    private void Add(ParticleKind kind, double x, double y, double vx, double vy, double gravity, double life, Color color) =>
        _particles.Add(new Particle
        {
            Kind = kind,
            X = x,
            Y = y,
            VelocityX = vx,
            VelocityY = vy,
            Gravity = gravity,
            Life = life,
            Color = color,
            Size = 0.8 + (_random.NextDouble() * 0.5),
        });

    private double Spread(double range) => (_random.NextDouble() - 0.5) * range;

    private Color RandomBrand() => _random.NextDouble() < 0.5 ? s_teal : s_violet;

    // Para onde a Clari está olhando: de -1 (esquerda) a 1 (direita)
    private double Look => Mood switch
    {
        MascotMood.Searching => Math.Sin(_time * 1.5),
        MascotMood.Sweeping => Math.Sin(_time * 4) * 0.7,
        MascotMood.Pointing => Math.Cos(PointAngle * Math.PI / 180) * 0.9,
        _ => 0,
    };

    private double Bob => Mood switch
    {
        MascotMood.Happy => -Math.Abs(Math.Sin(_time * 3.2)) * 9,
        MascotMood.Celebrating => -Math.Abs(Math.Sin(_time * 4.4)) * 20,
        MascotMood.Sleeping => Math.Sin(_time * 1.2) * 2.5,
        MascotMood.Sweeping => -Math.Abs(Math.Sin(_time * 8)) * 3,
        _ => Math.Sin(_time * 2.2) * 4,
    };

    private Point LensCenter() => new(100 + (Look * 50), 152 + (Math.Cos(_time * 3) * 3));

    private Point BroomTip() => new(140 + (Math.Sin(_time * 4) * 26), 184);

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

        // Sombra no chão: menor quando ela sobe
        var shadow = 1 + (bob / 50);
        drawingContext.DrawEllipse(Frozen(WithAlpha(Colors.Black, 0.32)), null, new Point(100, 188), 46 * shadow, 7 * shadow);

        var shiver = Mood == MascotMood.Worried ? Math.Sin(_time * 34) * 0.9 : 0;
        var breath = Mood == MascotMood.Sleeping ? 1 + (Math.Sin(_time * 1.2) * 0.02) : 1;
        var tilt = Mood switch
        {
            MascotMood.Sweeping => Math.Sin(_time * 4) * 5,
            MascotMood.Sleeping => 6,
            _ => look * 4,
        };

        drawingContext.PushTransform(new TranslateTransform(shiver, bob));
        drawingContext.PushTransform(new ScaleTransform(breath, 2 - breath, 100, 166));
        drawingContext.PushTransform(new RotateTransform(tilt, 100, 150));
        // Tudo que ela segura vai junto com o corpo (balanço, inclinação, tremor), para as mãos
        // nunca se soltarem da vassoura ou da lupa.
        DrawArms(drawingContext, behind: true);
        DrawAntenna(drawingContext);
        DrawBody(drawingContext);
        DrawFace(drawingContext, look);
        if (Mood == MascotMood.Sweeping)
        {
            DrawBroom(drawingContext);
        }

        if (Mood == MascotMood.Searching)
        {
            DrawMagnifier(drawingContext);
        }

        if (Mood == MascotMood.Guarding)
        {
            DrawShield(drawingContext);
        }

        DrawArms(drawingContext, behind: false);
        drawingContext.Pop();
        drawingContext.Pop();
        drawingContext.Pop();

        foreach (var particle in _particles)
        {
            DrawParticle(drawingContext, particle);
        }

        drawingContext.Pop();
        drawingContext.Pop();
    }

    private void DrawAntenna(DrawingContext dc)
    {
        var stem = new Pen(Frozen(WithAlpha(Color.FromRgb(0xC4, 0xC9, 0xD6), 0.9)), 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stem.Freeze();
        dc.DrawLine(stem, new Point(100, 52), new Point(100, 34));

        var twinkle = Mood switch
        {
            MascotMood.Happy or MascotMood.Celebrating => 1.25 + (Math.Sin(_time * 8) * 0.15),
            MascotMood.Sleeping => 0.75,
            _ => 1 + (Math.Sin(_time * 4) * 0.12),
        };
        var light = Mood == MascotMood.Sleeping ? 0.25 : Mood == MascotMood.Worried ? 0.35 : 0.55;
        var glow = new RadialGradientBrush(WithAlpha(Mood == MascotMood.Worried ? s_amber : s_teal, light), WithAlpha(s_teal, 0));
        glow.Freeze();
        dc.DrawEllipse(glow, null, new Point(100, 26), 18 * twinkle, 18 * twinkle);
        dc.PushTransform(new RotateTransform(Math.Sin(_time * 1.4) * 12, 100, 26));
        var star = Mood == MascotMood.Sleeping ? WithAlpha(Colors.White, 0.6) : Colors.White;
        dc.DrawGeometry(Frozen(star), null, Celebration.SparkleAt(new Point(100, 26), 11 * twinkle));
        dc.Pop();
    }

    private static void DrawBody(DrawingContext dc)
    {
        var body = new RectangleGeometry(new Rect(40, 50, 120, 116), 54, 52);
        body.Freeze();
        dc.DrawGeometry(BodyBrush(), null, body);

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
    }

    /// <summary>
    /// Os braços. Os que vão para fora são desenhados atrás do corpo, então o ombro "entra" nele
    /// em vez de parecer um palito colado; os que ficam na frente (segurando a vassoura ou a lupa,
    /// mãos juntas) vêm depois do rosto. Cada braço é uma curva com cotovelo, com um contorno
    /// escuro fino para se separar do corpo, e a mão é uma bolinha com brilho.
    /// </summary>
    private void DrawArms(DrawingContext dc, bool behind)
    {
        var left = new Point(52, 124);
        var right = new Point(148, 124);
        switch (Mood)
        {
            case MascotMood.Happy when behind:
            {
                // Um braço relaxado, o outro acenando
                var wave = Math.Sin(_time * 7);
                Limb(dc, left, new Point(30, 150), -6);
                Limb(dc, new Point(146, 116), new Point(176 + (wave * 6), 84 - (Math.Abs(wave) * 3)), 10);
                break;
            }

            case MascotMood.Celebrating when behind:
            {
                var swing = Math.Sin(_time * 9) * 6;
                Limb(dc, new Point(54, 114), new Point(24 - swing, 76), -10);
                Limb(dc, new Point(146, 114), new Point(176 + swing, 76), 10);
                break;
            }

            case MascotMood.Worried when !behind:
            {
                // Mãos juntinhas na frente da barriga, tremendo um pouco
                var shake = Math.Sin(_time * 30) * 1.2;
                Limb(dc, new Point(50, 128), new Point(90 + shake, 152), 8);
                Limb(dc, new Point(150, 128), new Point(110 + shake, 152), -8);
                break;
            }

            case MascotMood.Sweeping when !behind:
            {
                // As duas mãos no cabo, uma acima da outra
                var grip = BroomGrip();
                var (top, low) = BroomHandle(grip);
                Limb(dc, right, Along(top, low, 0.3), -8);
                Limb(dc, new Point(62, 140), Along(top, low, 0.62), 10);
                break;
            }

            case MascotMood.Searching:
                if (behind)
                {
                    Limb(dc, left, new Point(30, 150), -6);
                }
                else
                {
                    // O braço da lupa vem na frente
                    var lens = LensCenter();
                    Limb(dc, right, new Point(lens.X + 15, lens.Y - 15), -10);
                }

                break;

            case MascotMood.Pointing when behind:
            {
                // Estica o braço para onde aponta, com um tremidinho de ênfase; o outro fica na cintura
                var angle = PointAngle * Math.PI / 180;
                var toLeft = Math.Cos(angle) < 0;
                var shoulder = toLeft ? left : right;
                var reach = 50 + (Math.Sin(_time * 6) * 3);
                var hand = new Point(shoulder.X + (Math.Cos(angle) * reach), shoulder.Y + (Math.Sin(angle) * reach));
                Limb(dc, toLeft ? right : left, toLeft ? new Point(166, 150) : new Point(34, 150), toLeft ? 6 : -6);
                Limb(dc, shoulder, hand, 0);
                dc.DrawGeometry(Frozen(Colors.White), null, Celebration.SparkleAt(
                    new Point(hand.X + (Math.Cos(angle) * 16), hand.Y + (Math.Sin(angle) * 16)), 5 + (Math.Sin(_time * 8) * 1.5)));
                break;
            }

            case MascotMood.Guarding:
                if (behind)
                {
                    Limb(dc, left, new Point(30, 150), -6);
                }
                else
                {
                    // A mão segura a borda do escudo
                    Limb(dc, right, new Point(162, 140), -10);
                }

                break;

            case MascotMood.Sleeping when behind:
                // Braços caídos e moles
                Limb(dc, left, new Point(36, 154), -4);
                Limb(dc, right, new Point(164, 154), 4);
                break;
        }
    }

    private static Point Along(Point a, Point b, double t) => new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));

    /// <summary>Um braço do ombro até a mão; <paramref name="bend"/> empurra o cotovelo para o lado.</summary>
    private static void Limb(DrawingContext dc, Point from, Point to, double bend)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var length = Math.Max(1, Math.Sqrt((dx * dx) + (dy * dy)));
        var elbow = new Point(((from.X + to.X) / 2) + (-dy / length * bend), ((from.Y + to.Y) / 2) + (dx / length * bend));
        var curve = new StreamGeometry();
        using (var ctx = curve.Open())
        {
            ctx.BeginFigure(from, false, false);
            ctx.QuadraticBezierTo(elbow, to, true, true);
        }

        curve.Freeze();
        dc.DrawGeometry(null, s_limbOutline, curve);
        dc.DrawGeometry(null, s_limbPen, curve);
        dc.DrawEllipse(s_outlineBrush, null, to, 9.5, 9.5);
        dc.DrawEllipse(s_limbBrush, null, to, 8, 8);
        dc.DrawEllipse(s_handShine, null, new Point(to.X - 2.5, to.Y - 3), 3, 2.2);
    }

    private void DrawFace(DrawingContext dc, double look)
    {
        var visor = new RectangleGeometry(new Rect(56, 76, 88, 54), 26, 26);
        visor.Freeze();
        dc.DrawGeometry(Frozen(s_visor), null, visor);

        var cheekAlpha = Mood is MascotMood.Happy or MascotMood.Celebrating ? 0.6 : 0.4;
        var cheek = Frozen(WithAlpha(s_cheek, cheekAlpha));
        dc.DrawEllipse(cheek, null, new Point(52, 132), 8, 5);
        dc.DrawEllipse(cheek, null, new Point(148, 132), 8, 5);

        var shift = look * 7;
        const double eyeY = 99;
        var white = Frozen(Colors.White);
        var line = new Pen(white, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        line.Freeze();

        switch (Mood)
        {
            case MascotMood.Happy:
                foreach (var x in new[] { 82.0, 118.0 })
                {
                    dc.DrawGeometry(null, line, Curve(new Point(x - 8, eyeY + 3), new Point(x, eyeY - 9), new Point(x + 8, eyeY + 3)));
                }

                break;

            case MascotMood.Celebrating:
                foreach (var x in new[] { 82.0, 118.0 })
                {
                    dc.DrawGeometry(white, null, Celebration.SparkleAt(new Point(x, eyeY), 11 + (Math.Sin(_time * 10) * 1.5)));
                }

                break;

            case MascotMood.Sleeping:
                foreach (var x in new[] { 82.0, 118.0 })
                {
                    dc.DrawGeometry(null, line, Curve(new Point(x - 8, eyeY), new Point(x, eyeY + 7), new Point(x + 8, eyeY)));
                }

                break;

            default:
            {
                var blinking = _time >= _nextBlink && _time <= _nextBlink + 0.14;
                var height = blinking ? 3 : Mood == MascotMood.Worried ? 16 : 20;
                foreach (var x in new[] { 82.0, 118.0 })
                {
                    var rect = new Rect(x - 6 + shift, eyeY - (height / 2), 12, height);
                    dc.DrawRoundedRectangle(white, null, rect, 6, Math.Min(6, height / 2));
                    if (!blinking)
                    {
                        dc.DrawEllipse(Frozen(WithAlpha(s_teal, 0.9)), null, new Point(x + shift + 1.5, eyeY - 3), 2.2, 2.2);
                    }
                }

                if (Mood == MascotMood.Worried)
                {
                    // Sobrancelhas inclinadas para cima no meio
                    var brow = new Pen(white, 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    brow.Freeze();
                    dc.DrawLine(brow, new Point(73, 86), new Point(89, 81));
                    dc.DrawLine(brow, new Point(127, 86), new Point(111, 81));
                }

                break;
            }
        }

        // Boca
        var mouthPen = new Pen(Frozen(WithAlpha(s_teal, 0.95)), 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        mouthPen.Freeze();
        var mx = 100 + (shift * 0.6);
        if (IsTalking && Mood is not (MascotMood.Sleeping or MascotMood.Celebrating))
        {
            // Falando: a boca abre e fecha em ritmo irregular
            var talk = Math.Abs(Math.Sin(_time * 13)) * (0.6 + (0.4 * Math.Abs(Math.Sin(_time * 3.1))));
            dc.DrawEllipse(Frozen(s_teal), null, new Point(mx, 119), 6, 1.5 + (talk * 5.5));
            return;
        }

        switch (Mood)
        {
            case MascotMood.Celebrating:
            {
                // Boca aberta de alegria
                var open = new StreamGeometry();
                using (var ctx = open.Open())
                {
                    ctx.BeginFigure(new Point(mx - 9, 114), true, true);
                    ctx.LineTo(new Point(mx + 9, 114), false, false);
                    ctx.QuadraticBezierTo(new Point(mx, 132), new Point(mx - 9, 114), false, true);
                }

                open.Freeze();
                dc.DrawGeometry(Frozen(s_teal), null, open);
                break;
            }

            case MascotMood.Worried:
            {
                // Boquinha ondulada
                var wave = new StreamGeometry();
                using (var ctx = wave.Open())
                {
                    ctx.BeginFigure(new Point(mx - 9, 119), false, false);
                    ctx.QuadraticBezierTo(new Point(mx - 4.5, 115), new Point(mx, 119), true, false);
                    ctx.QuadraticBezierTo(new Point(mx + 4.5, 123), new Point(mx + 9, 119), true, false);
                }

                wave.Freeze();
                dc.DrawGeometry(null, mouthPen, wave);
                break;
            }

            case MascotMood.Sleeping:
                dc.DrawEllipse(null, mouthPen, new Point(mx, 119), 3, 3 + (Math.Sin(_time * 1.2) * 0.8));
                break;

            default:
            {
                var open = Mood == MascotMood.Happy ? 7 : Mood == MascotMood.Sweeping ? 5 : 4;
                dc.DrawGeometry(null, mouthPen, Curve(new Point(mx - 7, 117), new Point(mx, 117 + open), new Point(mx + 7, 117)));
                break;
            }
        }
    }

    private Point BroomGrip() => new(178 + (Math.Sin(_time * 4) * 6), 104);

    /// <summary>Ponta de cima e de baixo do cabo da vassoura.</summary>
    private (Point Top, Point Low) BroomHandle(Point grip)
    {
        var tip = BroomTip();
        return (grip, new Point(tip.X, tip.Y - 16));
    }

    private void DrawBroom(DrawingContext dc)
    {
        var tip = BroomTip();
        var (top, low) = BroomHandle(BroomGrip());

        var stick = new Pen(Frozen(Color.FromRgb(0xA8, 0x7B, 0x52)), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        stick.Freeze();
        dc.DrawLine(stick, top, low);

        // Cerdas: um trapézio âmbar com linhas
        var angle = Math.Atan2(tip.Y - top.Y, tip.X - top.X) * 180 / Math.PI - 90;
        dc.PushTransform(new RotateTransform(angle, tip.X, tip.Y - 12));
        var bristles = new StreamGeometry();
        using (var ctx = bristles.Open())
        {
            ctx.BeginFigure(new Point(tip.X - 7, tip.Y - 18), true, true);
            ctx.LineTo(new Point(tip.X + 7, tip.Y - 18), false, false);
            ctx.LineTo(new Point(tip.X + 15, tip.Y + 2), false, false);
            ctx.LineTo(new Point(tip.X - 15, tip.Y + 2), false, false);
        }

        bristles.Freeze();
        dc.DrawGeometry(Frozen(s_amber), null, bristles);
        var lines = new Pen(Frozen(WithAlpha(Color.FromRgb(0x7C, 0x4A, 0x03), 0.6)), 1.4);
        lines.Freeze();
        for (var i = -2; i <= 2; i++)
        {
            dc.DrawLine(lines, new Point(tip.X + (i * 2.4), tip.Y - 14), new Point(tip.X + (i * 5.5), tip.Y + 1));
        }

        dc.Pop();
    }

    /// <summary>O escudo, com um brilho que passa de tempos em tempos.</summary>
    private void DrawShield(DrawingContext dc)
    {
        const double x = 134;
        const double y = 146;
        var shield = new StreamGeometry();
        using (var ctx = shield.Open())
        {
            ctx.BeginFigure(new Point(x, y - 27), true, true);
            ctx.QuadraticBezierTo(new Point(x + 12, y - 19), new Point(x + 24, y - 19), true, true);
            ctx.LineTo(new Point(x + 24, y - 1), true, true);
            ctx.QuadraticBezierTo(new Point(x + 22, y + 18), new Point(x, y + 28), true, true);
            ctx.QuadraticBezierTo(new Point(x - 22, y + 18), new Point(x - 24, y - 1), true, true);
            ctx.LineTo(new Point(x - 24, y - 19), true, true);
            ctx.QuadraticBezierTo(new Point(x - 12, y - 19), new Point(x, y - 27), true, true);
        }

        shield.Freeze();
        var rim = new Pen(s_limbBrush, 4) { LineJoin = PenLineJoin.Round };
        rim.Freeze();
        dc.DrawGeometry(Frozen(Color.FromRgb(0x14, 0x18, 0x24)), rim, shield);

        var sweep = (_time % 3.6) / 0.9;
        if (sweep < 1)
        {
            dc.PushClip(shield);
            dc.PushTransform(new RotateTransform(20, x, y));
            dc.DrawRectangle(Frozen(WithAlpha(Colors.White, 0.22)), null, new Rect(x - 44 + (sweep * 80), y - 40, 9, 80));
            dc.Pop();
            dc.Pop();
        }

        var check = new Pen(Frozen(s_teal), 5.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        check.Freeze();
        dc.DrawLine(check, new Point(x - 10, y), new Point(x - 3, y + 8));
        dc.DrawLine(check, new Point(x - 3, y + 8), new Point(x + 11, y - 8));
    }

    private void DrawMagnifier(DrawingContext dc)
    {
        var lens = LensCenter();
        var hand = new Point(lens.X + 15, lens.Y - 15);

        var handle = new Pen(Frozen(Color.FromRgb(0x47, 0x4F, 0x66)), 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        handle.Freeze();
        dc.DrawLine(handle, hand, new Point(lens.X + 9, lens.Y - 9));

        var glass = new RadialGradientBrush(WithAlpha(s_teal, 0.45), WithAlpha(s_teal, 0.18));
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

    private static void DrawParticle(DrawingContext dc, Particle p)
    {
        var t = p.Age / p.Life;
        var fade = p.Kind == ParticleKind.Z ? Math.Min(1, t * 4) * (1 - t) : 1 - t;
        var brush = Frozen(WithAlpha(p.Color, fade * (p.Kind == ParticleKind.Dust ? 0.6 : 0.95)));
        var at = new Point(p.X, p.Y);
        switch (p.Kind)
        {
            case ParticleKind.Star:
                dc.DrawGeometry(brush, null, Celebration.SparkleAt(at, 6 * p.Size * (1 - (t * 0.4))));
                break;

            case ParticleKind.Dust:
            {
                var r = (3 + (t * 7)) * p.Size;
                dc.DrawEllipse(brush, null, at, r, r);
                break;
            }

            case ParticleKind.Drop:
            {
                var drop = new StreamGeometry();
                using (var ctx = drop.Open())
                {
                    ctx.BeginFigure(new Point(at.X, at.Y - 7), true, true);
                    ctx.QuadraticBezierTo(new Point(at.X + 6, at.Y + 1), new Point(at.X, at.Y + 4), false, true);
                    ctx.QuadraticBezierTo(new Point(at.X - 6, at.Y + 1), new Point(at.X, at.Y - 7), false, true);
                }

                drop.Freeze();
                dc.DrawGeometry(brush, null, drop);
                break;
            }

            case ParticleKind.Z:
            {
                // Um "Z" desenhado em três traços, crescendo enquanto sobe
                var s = 5 + (t * 6);
                var pen = new Pen(brush, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                pen.Freeze();
                var z = new StreamGeometry();
                using (var ctx = z.Open())
                {
                    ctx.BeginFigure(new Point(at.X - s, at.Y - s), false, false);
                    ctx.LineTo(new Point(at.X + s, at.Y - s), true, true);
                    ctx.LineTo(new Point(at.X - s, at.Y + s), true, true);
                    ctx.LineTo(new Point(at.X + s, at.Y + s), true, true);
                }

                z.Freeze();
                dc.DrawGeometry(null, pen, z);
                break;
            }

            default:
                dc.DrawEllipse(brush, null, at, 2.6 * p.Size, 2.6 * p.Size);
                break;
        }
    }

    private static StreamGeometry Curve(Point start, Point control, Point end)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.QuadraticBezierTo(control, end, true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static LinearGradientBrush BodyBrush()
    {
        var brush = new LinearGradientBrush(s_teal, s_violet, new Point(0.15, 0), new Point(0.85, 1));
        brush.Freeze();
        return brush;
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B);

    private enum ParticleKind
    {
        Star,
        Dot,
        Dust,
        Drop,
        Z,
    }

    private sealed class Particle
    {
        public ParticleKind Kind { get; init; }

        public double X { get; set; }

        public double Y { get; set; }

        public double VelocityX { get; init; }

        public double VelocityY { get; set; }

        public double Gravity { get; init; }

        public double Life { get; init; }

        public double Age { get; set; }

        public double Size { get; init; }

        public Color Color { get; init; }
    }
}
