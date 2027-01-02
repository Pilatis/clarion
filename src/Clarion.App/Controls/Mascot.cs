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
/// A Clari, mascote e rosto do Clarion: uma robozinha 3D com o gradiente da marca, um visor no
/// rosto e o brilho de quatro pontas da logo na antena. O corpo, os braços e os objetos são imagens
/// (<see cref="MascotSprites"/>); rosto, estrela e partículas são desenhados por cima, para ela
/// piscar, olhar e reagir. Só anima enquanto está visível, e fica parada se o Windows estiver com
/// as animações desligadas.
/// </summary>
public sealed class Mascot : FrameworkElement
{
    // As peças são montadas num quadro de 200 x 200; a folga em volta é para mãos, pulos e brilhos.
    private const double FrameSize = 216;
    private const double FrameLeft = 8;
    private const double FrameTop = 12;

    private const double EyeY = 97;
    private const double LensRadius = 21.5;
    private const double LensReach = 57;     // do cabo da lupa, na mão, até o meio da lente
    private const double RaisedHand = -56.7; // para onde cada braço já aponta na imagem, em graus
    private const double LoweredHand = 66.4;

    private static readonly Point s_feet = new(100, 176);
    private static readonly Point s_rightShoulder = At(776, 578);
    private static readonly Point s_leftShoulder = At(222, 578);
    private static readonly Point s_star = At(698, 160);
    private static readonly double[] s_eyes = [At(423, 0).X, At(600, 0).X];

    private static readonly Color s_teal = Color.FromRgb(0x2D, 0xD4, 0xBF);
    private static readonly Color s_violet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color s_amber = Color.FromRgb(0xF5, 0x9E, 0x0B);
    private static readonly Color s_dust = Color.FromRgb(0x94, 0xA3, 0xB8);
    private static readonly Color s_drop = Color.FromRgb(0x7D, 0xD3, 0xFC);

    private static readonly Brush s_shadow = Frozen(WithAlpha(Colors.Black, 0.32));
    private static readonly Brush s_tealBrush = Frozen(s_teal);
    private static readonly Brush s_eyeHalo = Frozen(WithAlpha(Colors.White, 0.13));
    private static readonly Brush s_mouth = Frozen(Color.FromRgb(0x2B, 0xEB, 0xF0));
    private static readonly Brush s_tongue = Frozen(Color.FromRgb(0xFF, 0x78, 0xBE));
    private static readonly Brush s_lensBack = Frozen(Color.FromRgb(0x0B, 0x14, 0x20));
    private static readonly Brush s_lensTint = Frozen(WithAlpha(s_teal, 0.13));
    private static readonly Brush s_shieldShine = Frozen(WithAlpha(Colors.White, 0.24));
    private static readonly Brush s_glow = Glow(Color.FromRgb(0x8C, 0xFF, 0xF0), s_teal);
    private static readonly Brush s_worriedGlow = Glow(Color.FromRgb(0xFF, 0xD8, 0x8C), s_amber);

    private static readonly Pen s_eyePen = FrozenPen(Brushes.White, 4.6);
    private static readonly Pen s_closedEyePen = FrozenPen(Brushes.White, 3.6);
    private static readonly Pen s_browPen = FrozenPen(Brushes.White, 3);
    private static readonly Pen s_mouthPen = FrozenPen(s_mouth, 3.4);
    private static readonly Pen s_glintPen = FrozenPen(Frozen(WithAlpha(Colors.White, 0.75)), 2.6);

    private static readonly Geometry s_shieldShape = Frozen(Geometry.Parse("M0,-24 L19,-17 L18,6 L0,24 L-18,6 L-19,-17 Z"));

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
    private double _time = 0.45; // começa com o aceno no meio, para a pose parada também ficar boa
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
                // Algo "encontrado" sobe da lupa
                _nextParticle = _time + 0.6 + (_random.NextDouble() * 0.9);
                Add(ParticleKind.Star, s_eyes[1] + Spread(30), 74, Spread(30), -46, 0, 1.2, RandomBrand());
                break;

            case MascotMood.Sweeping:
            {
                // Poeira saindo da vassoura
                _nextParticle = _time + 0.12;
                var direction = Math.Cos(_time * 4) > 0 ? 1 : -1;
                Add(ParticleKind.Dust, 178 - (Math.Sin(_time * 4) * 8) + Spread(24), 184, direction * (20 + (_random.NextDouble() * 40)), -20 - (_random.NextDouble() * 30), 30, 0.7, s_dust);
                break;
            }

            case MascotMood.Celebrating:
                _nextParticle = _time + 0.35;
                Confetti(2);
                break;

            case MascotMood.Worried:
                _nextParticle = _time + 1.6;
                Add(ParticleKind.Drop, 161, 52, 4, 10, 70, 1.1, s_drop);
                break;

            case MascotMood.Sleeping:
                _nextParticle = _time + 1.3;
                Add(ParticleKind.Z, 176, 66, 10, -22, 0, 2.4, Color.FromRgb(0xC4, 0xC9, 0xD6));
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
        MascotMood.Happy => -Math.Abs(Math.Sin(_time * 3.2)) * 7,
        MascotMood.Celebrating => -Math.Abs(Math.Sin(_time * 4.4)) * 11,
        MascotMood.Sleeping => Math.Sin(_time * 1.2) * 1.5,
        MascotMood.Sweeping => -Math.Abs(Math.Sin(_time * 8)) * 3,
        _ => Math.Sin(_time * 2.2) * 3,
    };

    private double Tilt => Mood switch
    {
        MascotMood.Sweeping => Math.Sin(_time * 4) * 4,
        MascotMood.Celebrating => Math.Sin(_time * 4.4) * 3,
        MascotMood.Sleeping => 5,
        _ => Look * 4,
    };

    private bool IsBlinking => _time >= _nextBlink;

    // Para que lado o braço estica quando ela aponta
    private bool PointsLeft => Mood == MascotMood.Pointing && Math.Cos(PointAngle * Math.PI / 180) < 0;

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var scale = Math.Min(ActualWidth, ActualHeight) / FrameSize;
        var sprites = MascotSprites.For(scale * VisualTreeHelper.GetDpi(this).DpiScaleX);
        drawingContext.PushTransform(new MatrixTransform(
            scale, 0, 0, scale, ((ActualWidth - (FrameSize * scale)) / 2) + (FrameLeft * scale), ((ActualHeight - (FrameSize * scale)) / 2) + (FrameTop * scale)));

        // Apontando, ela chega para o lado para o braço esticado caber
        var aside = Mood == MascotMood.Pointing ? Look * -14 : 0;
        var bob = Bob;

        // Sombra no chão: menor quando ela sobe
        var shadow = 1 + (bob / 50);
        drawingContext.DrawEllipse(s_shadow, null, new Point(100 + aside, 188), 46 * shadow, 6 * shadow);

        // Tudo que ela segura vai junto com o corpo, para a mão nunca se soltar da vassoura ou da lupa
        drawingContext.PushTransform(new MatrixTransform(BodyMotion(bob, aside)));
        DrawArm(drawingContext, sprites, right: false);
        if (Mood is not (MascotMood.Searching or MascotMood.Sweeping))
        {
            DrawArm(drawingContext, sprites, right: true);
        }

        DrawSprite(drawingContext, sprites.Body, At(215, 194));
        DrawStar(drawingContext);
        DrawFace(drawingContext);
        switch (Mood)
        {
            case MascotMood.Searching:
                DrawMagnifier(drawingContext, sprites);
                DrawArm(drawingContext, sprites, right: true);
                break;

            case MascotMood.Sweeping:
                DrawHeld(drawingContext, sprites.Broom, RightHand(), Math.Sin(_time * 4) * 11, new Point(21.3, 51.8));
                DrawArm(drawingContext, sprites, right: true);
                break;

            case MascotMood.Guarding:
                DrawShield(drawingContext, sprites);
                break;

            case MascotMood.Pointing:
                DrawPointSparkle(drawingContext);
                break;
        }

        drawingContext.Pop();

        // Com as animações desligadas as partículas ficariam paradas em cima do rosto
        if (_running)
        {
            foreach (var particle in _particles)
            {
                DrawParticle(drawingContext, particle);
            }
        }

        drawingContext.Pop();
    }

    /// <summary>Inclinação, respiração, tremor e pulo do corpo inteiro, com os pés como apoio.</summary>
    private Matrix BodyMotion(double bob, double aside)
    {
        // Achata um pouco quando toca o chão, e respira fundo enquanto dorme
        var squash = Mood switch
        {
            MascotMood.Happy or MascotMood.Celebrating => Math.Max(0, 1 + (bob / 4)) * 0.045,
            MascotMood.Sleeping => Math.Sin(_time * 1.2) * 0.018,
            _ => 0,
        };
        var shiver = Mood == MascotMood.Worried ? Math.Sin(_time * 34) * 0.7 : 0;

        var motion = Matrix.Identity;
        motion.ScaleAt(1 + (squash * 0.6), 1 - squash, s_feet.X, s_feet.Y);
        motion.RotateAt(Tilt, s_feet.X, s_feet.Y);
        motion.Translate(aside + shiver, bob);
        return motion;
    }

    private static void DrawSprite(DrawingContext dc, MascotSprites.Sprite sprite, Point corner) =>
        dc.DrawImage(sprite.Image, new Rect(corner.X, corner.Y, sprite.Width, sprite.Height));

    /// <summary>Um objeto solto, girado em torno de <paramref name="grip"/>, o ponto dele que fica em <paramref name="at"/>.</summary>
    private static void DrawHeld(DrawingContext dc, MascotSprites.Sprite sprite, Point at, double degrees, Point grip)
    {
        dc.PushTransform(new RotateTransform(degrees, at.X, at.Y));
        DrawSprite(dc, sprite, new Point(at.X - grip.X, at.Y - grip.Y));
        dc.Pop();
    }

    /// <summary>Como está cada braço. O ângulo é o giro no ombro, em graus; positivo abre o braço para fora.</summary>
    private (bool Raised, double Degrees) ArmPose(bool right)
    {
        if (Mood == MascotMood.Celebrating)
        {
            return (true, (Math.Sin(_time * 9) * 8) - 2);
        }

        if (Mood == MascotMood.Pointing && right != PointsLeft)
        {
            // O ângulo visto pelo lado do braço, com um tremidinho de ênfase
            var radians = PointAngle * Math.PI / 180;
            var target = (Math.Atan2(Math.Sin(radians), Math.Abs(Math.Cos(radians))) * 180 / Math.PI) + (Math.Sin(_time * 6) * 2.5);
            return target < 35 ? (true, target - RaisedHand) : (false, LoweredHand - target);
        }

        if (!right)
        {
            return (false, (Math.Sin(_time * 2.2) * 3) + (Mood == MascotMood.Sweeping ? 8 : 0));
        }

        return Mood switch
        {
            MascotMood.Searching => (true, -11 + (Look * 4)),
            MascotMood.Sweeping => (false, 4 + (Math.Sin(_time * 4) * 4)),
            MascotMood.Happy => (true, 3 + (Math.Sin(_time * 7) * 9)),
            _ => (false, Math.Sin(_time * 2.2) * 2),
        };
    }

    /// <summary>
    /// Há uma imagem do braço direito levantado e uma do esquerdo abaixado; os outros dois são o espelho.
    /// </summary>
    private void DrawArm(DrawingContext dc, MascotSprites sprites, bool right)
    {
        var (raised, degrees) = ArmPose(right);
        var mirrored = right != raised;
        if (mirrored)
        {
            dc.PushTransform(new ScaleTransform(-1, 1, 100, 0));
        }

        // Quanto mais o braço gira, mais o ombro entra no corpo, para não aparecer o corte
        var shoulder = raised ? s_rightShoulder : s_leftShoulder;
        var tuck = Math.Min(1, Math.Abs(degrees) / 55) * (raised ? -4 : 4);
        dc.PushTransform(new TranslateTransform(tuck, 0));
        dc.PushTransform(new RotateTransform(degrees, shoulder.X, shoulder.Y));
        if (raised)
        {
            DrawSprite(dc, sprites.RaisedArm, At(776, 350));
        }
        else
        {
            DrawSprite(dc, sprites.LoweredArm, At(96, 533));
        }

        dc.Pop();
        dc.Pop();
        if (mirrored)
        {
            dc.Pop();
        }
    }

    /// <summary>Onde fica a mão direita, já com o giro do braço.</summary>
    private Point RightHand()
    {
        var (raised, degrees) = ArmPose(right: true);
        var turn = Matrix.Identity;
        turn.Rotate(raised ? degrees : -degrees);
        return s_rightShoulder + turn.Transform(raised ? new Vector(21, -32) : new Vector(14, 32));
    }

    private void DrawPointSparkle(DrawingContext dc)
    {
        var angle = PointAngle * Math.PI / 180;
        var shoulder = PointsLeft ? s_leftShoulder : s_rightShoulder;
        var tip = new Point(shoulder.X + (Math.Cos(angle) * 57), shoulder.Y + (Math.Sin(angle) * 57));
        dc.DrawGeometry(Brushes.White, null, Celebration.SparkleAt(tip, 5 + (Math.Sin(_time * 8) * 1.5)));
    }

    private void DrawStar(DrawingContext dc)
    {
        var (pulse, light) = Mood switch
        {
            MascotMood.Happy or MascotMood.Celebrating => (1.06 + (Math.Sin(_time * 6) * 0.1), 1.0),
            MascotMood.Sleeping => (0.86 + (Math.Sin(_time * 1.2) * 0.04), 0.4),
            MascotMood.Worried => (0.95 + (Math.Sin(_time * 5) * 0.05), 0.8),
            _ => (1 + (Math.Sin(_time * 3) * 0.07), 1.0),
        };
        dc.PushOpacity(light);
        dc.DrawEllipse(Mood == MascotMood.Worried ? s_worriedGlow : s_glow, null, s_star, 27 * pulse, 27 * pulse);
        dc.Pop();
        dc.PushOpacity(Mood == MascotMood.Sleeping ? 0.65 : 1);
        dc.PushTransform(new RotateTransform(Math.Sin(_time * 1.4) * 6, s_star.X, s_star.Y));
        dc.DrawGeometry(Brushes.White, null, Celebration.SparkleAt(s_star, 17.5 * pulse, 0.16));
        dc.Pop();
        dc.Pop();
    }

    private void DrawFace(DrawingContext dc)
    {
        // Para onde o rosto inteiro se desloca
        var gaze = Mood switch
        {
            MascotMood.Worried => new Vector(-2 + (Math.Sin(_time * 1.5) * 1.5), 2),
            MascotMood.Pointing => new Vector(Look * 5.5, Math.Sin(PointAngle * Math.PI / 180) * 4.5),
            _ => new Vector(Look * 5, 0),
        };
        var smiling = Mood == MascotMood.Happy && _time % 5.4 > 3.2;

        foreach (var x in s_eyes)
        {
            switch (Mood)
            {
                case MascotMood.Celebrating:
                    dc.DrawEllipse(s_eyeHalo, null, new Point(x, EyeY), 12, 12);
                    dc.DrawGeometry(Brushes.White, null, Celebration.SparkleAt(new Point(x, EyeY), 14 + (Math.Sin(_time * 10) * 1.5), 0.16));
                    break;

                case MascotMood.Sleeping:
                    dc.DrawGeometry(null, s_closedEyePen, Curve(new Point(x - 8, 96), new Point(x, 105), new Point(x + 8, 96)));
                    break;

                case MascotMood.Happy when smiling:
                    dc.DrawGeometry(null, s_eyePen, Curve(new Point(x - 8.5, 99.5), new Point(x, 84), new Point(x + 8.5, 99.5)));
                    break;

                default:
                    DrawEye(dc, new Point(x, EyeY) + gaze, 1);
                    break;
            }
        }

        if (Mood == MascotMood.Worried)
        {
            // Sobrancelhas inclinadas para cima no meio
            var lift = Math.Sin(_time * 1.5) * 0.7;
            dc.DrawLine(s_browPen, new Point(s_eyes[0] - 9.5, 81.6 - lift), new Point(s_eyes[0] + 5.3, 75.1 - lift));
            dc.DrawLine(s_browPen, new Point(s_eyes[1] + 9.5, 81.6 - lift), new Point(s_eyes[1] - 5.3, 75.1 - lift));
        }

        DrawMouth(dc, new Point(102.5, 107.5) + (gaze * 0.6), smiling);
    }

    private void DrawEye(DrawingContext dc, Point center, double size)
    {
        var width = 9.2 * size;
        var height = IsBlinking ? 1.5 : (Mood == MascotMood.Worried ? 10.4 : 12.8) * size;
        dc.DrawEllipse(s_eyeHalo, null, center, width + 1.8, height + 1.8);
        dc.DrawEllipse(Brushes.White, null, center, width, height);
        if (!IsBlinking)
        {
            dc.DrawEllipse(s_tealBrush, null, center + new Vector(3.4 * size, height * -0.47), 2.6 * size, 3.1 * size);
        }
    }

    private void DrawMouth(DrawingContext dc, Point at, bool smiling)
    {
        if (IsTalking && Mood is not (MascotMood.Sleeping or MascotMood.Celebrating))
        {
            // Falando: a boca abre e fecha em ritmo irregular
            var open = Math.Abs(Math.Sin(_time * 13)) * (0.6 + (0.4 * Math.Abs(Math.Sin(_time * 3.1))));
            var center = at + new Vector(0, 3.5);
            dc.DrawEllipse(s_mouth, null, center, 6.3 - (1.2 * open), 1.6 + (4.4 * open));
            if (open > 0.35)
            {
                dc.DrawEllipse(s_tongue, null, center + new Vector(0, 1.6 + (1.4 * open)), 3, 1.9 * open);
            }

            return;
        }

        switch (Mood)
        {
            case MascotMood.Celebrating:
            {
                // Boca aberta de alegria
                var laugh = new StreamGeometry();
                using (var ctx = laugh.Open())
                {
                    ctx.BeginFigure(at + new Vector(-9, 0), true, true);
                    ctx.LineTo(at + new Vector(9, 0), false, false);
                    ctx.QuadraticBezierTo(at + new Vector(8, 10), at + new Vector(0, 10), false, true);
                    ctx.QuadraticBezierTo(at + new Vector(-8, 10), at + new Vector(-9, 0), false, true);
                }

                dc.DrawGeometry(s_mouth, null, Frozen(laugh));
                break;
            }

            case MascotMood.Worried:
            {
                // Boquinha ondulada
                var wave = new StreamGeometry();
                using (var ctx = wave.Open())
                {
                    ctx.BeginFigure(at + new Vector(-7.6, 3.5), false, false);
                    ctx.QuadraticBezierTo(at + new Vector(-3.8, -0.5), at + new Vector(0, 3.5), true, true);
                    ctx.QuadraticBezierTo(at + new Vector(3.8, 7.5), at + new Vector(7.6, 3.5), true, true);
                }

                dc.DrawGeometry(null, s_mouthPen, Frozen(wave));
                break;
            }

            case MascotMood.Sleeping:
            {
                var breath = Math.Sin(_time * 1.2);
                dc.DrawEllipse(s_mouth, null, at + new Vector(0, 3.5), 2.6 + (breath * 0.6), 2.6 + (breath * 0.9));
                break;
            }

            default:
                dc.DrawGeometry(null, s_mouthPen, Curve(at + new Vector(-7, 1), at + new Vector(0, smiling ? 12 : 10), at + new Vector(7, 1)));
                break;
        }
    }

    /// <summary>O cabo sai da mão e a lente fica sobre o olho direito, que aparece maior dentro dela.</summary>
    private void DrawMagnifier(DrawingContext dc, MascotSprites sprites)
    {
        var hand = RightHand();
        var eye = new Point(s_eyes[1] + (Look * 6), EyeY + (Math.Cos(_time * 3) * 1.5));
        var handle = hand - eye;
        var angle = Math.Atan2(handle.Y, handle.X);
        handle.Normalize();
        var lens = hand - (handle * LensReach);

        var glass = Frozen(new EllipseGeometry(lens, LensRadius, LensRadius));
        dc.PushClip(glass);
        dc.DrawGeometry(s_lensBack, null, glass);
        DrawEye(dc, lens + new Vector(Look * 3, 0), 1.28);
        dc.DrawGeometry(s_lensTint, null, glass);
        dc.Pop();
        dc.DrawGeometry(null, s_glintPen, Curve(lens + new Vector(-16.8, -2.7), lens + new Vector(-15.6, -11.6), lens + new Vector(-6.3, -15.8)));
        DrawHeld(dc, sprites.Magnifier, lens, (angle * 180 / Math.PI) - 90, new Point(30, 29.9));
    }

    /// <summary>O escudo, com um brilho que passa de tempos em tempos.</summary>
    private void DrawShield(DrawingContext dc, MascotSprites sprites)
    {
        var center = new Point(166, 145 + (Math.Sin(_time * 2.2) * 1.2));
        DrawHeld(dc, sprites.Shield, center, Math.Sin(_time * 1.6) * 2, new Point(28.3, 33.2));

        var sweep = (_time % 3.6) / 0.9;
        if (sweep < 1)
        {
            dc.PushTransform(new TranslateTransform(center.X, center.Y));
            dc.PushClip(s_shieldShape);
            dc.PushTransform(new RotateTransform(20));
            dc.DrawRectangle(s_shieldShine, null, new Rect(-44 + (sweep * 80), -40, 9, 80));
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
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

    // Leva um ponto da imagem de 1024 x 1024, de onde as peças saíram, para o quadro de 200 x 200
    private static Point At(double x, double y) =>
        new(100 + ((x - 499) * MascotSprites.UnitsPerPixel), 176 + ((y - 853) * MascotSprites.UnitsPerPixel));

    private static RadialGradientBrush Glow(Color center, Color edge) => Frozen(new RadialGradientBrush(
    [
        new GradientStop(WithAlpha(center, 0.7), 0),
        new GradientStop(WithAlpha(edge, 0.22), 0.45),
        new GradientStop(WithAlpha(edge, 0), 1),
    ]));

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
