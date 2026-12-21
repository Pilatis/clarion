using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Clarion.App.Controls;

/// <summary>
/// Aviso do resultado de uma ação. Aparece deslizando com um ícone animado, mostra uma linha
/// que vai encolhendo até ele sumir sozinho e pausa enquanto o mouse está em cima (para dar
/// tempo de ler). Abre quando <see cref="Text"/> ganha um valor; ao expirar, chama
/// <see cref="DismissCommand"/>, que deve limpar o texto. Se tiver conteúdo próprio, mostra
/// o conteúdo no lugar do texto.
/// </summary>
[TemplatePart(Name = "PART_Icon", Type = typeof(ToastIcon))]
[TemplatePart(Name = "PART_Bar", Type = typeof(FrameworkElement))]
public sealed class ActionToast : ContentControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(ActionToast), new PropertyMetadata(null, OnTextChanged));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(ToastGlyph), typeof(ActionToast), new PropertyMetadata(ToastGlyph.Done));

    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError), typeof(bool), typeof(ActionToast), new PropertyMetadata(false));

    public static readonly DependencyProperty SecondsProperty = DependencyProperty.Register(
        nameof(Seconds), typeof(double), typeof(ActionToast), new PropertyMetadata(6.0));

    public static readonly DependencyProperty DismissCommandProperty = DependencyProperty.Register(
        nameof(DismissCommand), typeof(ICommand), typeof(ActionToast));

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly TranslateTransform _slide = new();
    private readonly ScaleTransform _fold = new(1, 1);
    private readonly DispatcherTimer _collapse = new() { Interval = TimeSpan.FromSeconds(0.32) };
    private Thickness? _margin;
    private ToastIcon? _icon;
    private FrameworkElement? _bar;
    private double _left;
    private DateTime _lastTick;

    public ActionToast()
    {
        Visibility = Visibility.Collapsed;
        RenderTransform = _slide;
        LayoutTransform = _fold;
        _clock.Tick += OnTick;
        _collapse.Tick += (_, _) =>
        {
            _collapse.Stop();
            if (string.IsNullOrEmpty(Text))
            {
                Visibility = Visibility.Collapsed;
                _fold.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _fold.ScaleY = 1;
                BeginAnimation(MarginProperty, null);
            }
        };
        Unloaded += (_, _) => _clock.Stop();
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public ToastGlyph Glyph
    {
        get => (ToastGlyph)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    /// <summary>Quanto tempo o aviso fica na tela. Avisos de erro ficam 50% a mais.</summary>
    public double Seconds
    {
        get => (double)GetValue(SecondsProperty);
        set => SetValue(SecondsProperty, value);
    }

    public ICommand? DismissCommand
    {
        get => (ICommand?)GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _icon = GetTemplateChild("PART_Icon") as ToastIcon;
        _bar = GetTemplateChild("PART_Bar") as FrameworkElement;
        if (_bar is not null)
        {
            _bar.RenderTransformOrigin = new Point(0, 0.5);
            _bar.RenderTransform = new ScaleTransform(1, 1);
        }
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var toast = (ActionToast)d;
        if (string.IsNullOrEmpty(e.NewValue as string))
        {
            toast.Hide();
        }
        else
        {
            toast.Open();
        }
    }

    private void Open()
    {
        _left = Seconds * (IsError ? 1.5 : 1);
        _lastTick = DateTime.UtcNow;
        SetBar(1);
        _collapse.Stop();
        _margin ??= Margin;
        BeginAnimation(MarginProperty, null);
        Margin = _margin.Value;
        _fold.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _fold.ScaleY = 1;
        Visibility = Visibility.Visible;
        ApplyTemplate();

        var duration = TimeSpan.FromSeconds(Animated ? 0.35 : 0);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-14, 0, duration) { EasingFunction = ease });
        _icon?.Play();
        _clock.Start();
    }

    private void Hide()
    {
        _clock.Stop();
        if (Visibility != Visibility.Visible)
        {
            return;
        }

        // Some e fecha o espaço junto (altura e margem), para a página subir suave
        var duration = TimeSpan.FromSeconds(Animated ? 0.28 : 0);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        _margin ??= Margin;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(Animated ? 0.18 : 0)));
        _fold.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, duration) { EasingFunction = ease });
        BeginAnimation(MarginProperty, new ThicknessAnimation(new Thickness(_margin.Value.Left, 0, _margin.Value.Right, 0), duration) { EasingFunction = ease });

        // Esconde de vez logo depois, sem depender do evento da animação
        _collapse.Stop();
        _collapse.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var dt = (now - _lastTick).TotalSeconds;
        _lastTick = now;

        // Com o mouse em cima, o tempo para
        if (IsMouseOver || IsKeyboardFocusWithin)
        {
            return;
        }

        _left -= dt;
        var total = Seconds * (IsError ? 1.5 : 1);
        SetBar(Math.Max(0, _left / total));
        if (_left <= 0)
        {
            _clock.Stop();
            if (DismissCommand?.CanExecute(null) == true)
            {
                DismissCommand.Execute(null);
            }
            else
            {
                Hide();
            }
        }
    }

    private void SetBar(double fraction)
    {
        if (_bar?.RenderTransform is ScaleTransform scale)
        {
            scale.ScaleX = fraction;
        }
    }
}
