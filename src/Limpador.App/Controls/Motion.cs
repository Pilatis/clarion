using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Limpador.Core.Formatting;

namespace Limpador.App.Controls;

/// <summary>
/// Pequenas animações reaproveitáveis, ligadas por propriedades anexadas no XAML:
/// números que sobem contando, entrada em sequência, cartões que levantam no hover
/// e botões que afundam de leve no clique.
/// </summary>
public static class Motion
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly IEasingFunction s_easeOut = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction s_spring = Freeze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 });

    // ---------- Número que conta até o valor ----------

    /// <summary>Valor final. O texto anima do valor atual (ou de zero, na primeira vez) até ele.</summary>
    public static readonly DependencyProperty CountToProperty = DependencyProperty.RegisterAttached(
        "CountTo", typeof(double), typeof(Motion), new PropertyMetadata(double.NaN, OnCountToChanged));

    /// <summary>"bytes" para tamanhos (ex.: 1,2 GB) ou um formato .NET como "{0:0}%".</summary>
    public static readonly DependencyProperty CountFormatProperty = DependencyProperty.RegisterAttached(
        "CountFormat", typeof(string), typeof(Motion), new PropertyMetadata("{0:0}", OnCountFormatChanged));

    private static readonly DependencyProperty CountValueProperty = DependencyProperty.RegisterAttached(
        "CountValue", typeof(double), typeof(Motion), new PropertyMetadata(0.0, OnCountValueChanged));

    public static double GetCountTo(DependencyObject d) => (double)d.GetValue(CountToProperty);

    public static void SetCountTo(DependencyObject d, double value) => d.SetValue(CountToProperty, value);

    public static string GetCountFormat(DependencyObject d) => (string)d.GetValue(CountFormatProperty);

    public static void SetCountFormat(DependencyObject d, string value) => d.SetValue(CountFormatProperty, value);

    private static void OnCountToChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text || e.NewValue is not double target || double.IsNaN(target))
        {
            return;
        }

        var from = (double)text.GetValue(CountValueProperty);
        var distance = Math.Abs(target - from);
        if (distance < double.Epsilon)
        {
            text.Text = FormatCount(text, target);
            return;
        }

        // Mudanças pequenas (o uso de memória variando 1%) animam rápido; a primeira contagem demora mais.
        var seconds = double.IsNaN((double)e.OldValue) ? 1.1 : 0.45;
        var animation = new DoubleAnimation(from, target, TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = s_easeOut,
            FillBehavior = FillBehavior.HoldEnd,
        };
        text.BeginAnimation(CountValueProperty, animation);
    }

    private static void OnCountFormatChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock text && !double.IsNaN(GetCountTo(text)))
        {
            text.Text = FormatCount(text, (double)text.GetValue(CountValueProperty));
        }
    }

    private static void OnCountValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBlock text)
        {
            text.Text = FormatCount(text, (double)e.NewValue);
        }
    }

    private static string FormatCount(TextBlock text, double value)
    {
        var format = GetCountFormat(text);
        return format == "bytes"
            ? ByteSize.Format((long)Math.Max(0, value))
            : string.Format(s_culture, format, value);
    }

    // ---------- Entrada em sequência ----------

    /// <summary>Posição do item numa sequência: cada um aparece um pouco depois do anterior.</summary>
    public static readonly DependencyProperty EnterIndexProperty = DependencyProperty.RegisterAttached(
        "EnterIndex", typeof(int), typeof(Motion), new PropertyMetadata(-1, OnEnterIndexChanged));

    public static int GetEnterIndex(DependencyObject d) => (int)d.GetValue(EnterIndexProperty);

    public static void SetEnterIndex(DependencyObject d, int value) => d.SetValue(EnterIndexProperty, value);

    private static void OnEnterIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || (int)e.OldValue >= 0)
        {
            return;
        }

        element.Opacity = 0;
        if (element.IsLoaded)
        {
            PlayEnter(element);
        }
        else
        {
            element.Loaded += (_, _) => PlayEnter(element);
        }
    }

    private static void PlayEnter(FrameworkElement element)
    {
        var delay = TimeSpan.FromMilliseconds(90 + (70 * Math.Max(0, GetEnterIndex(element))));
        var translate = EnsureTranslate(element);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.35))
        {
            BeginTime = delay,
            EasingFunction = s_easeOut,
        });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromSeconds(0.45))
        {
            BeginTime = delay,
            EasingFunction = s_easeOut,
        });
    }

    // ---------- Cartão que levanta no hover ----------

    public static readonly DependencyProperty LiftProperty = DependencyProperty.RegisterAttached(
        "Lift", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnLiftChanged));

    public static bool GetLift(DependencyObject d) => (bool)d.GetValue(LiftProperty);

    public static void SetLift(DependencyObject d, bool value) => d.SetValue(LiftProperty, value);

    private static void OnLiftChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        if (e.NewValue is true)
        {
            element.MouseEnter += OnLiftEnter;
            element.MouseLeave += OnLiftLeave;
        }
        else
        {
            element.MouseEnter -= OnLiftEnter;
            element.MouseLeave -= OnLiftLeave;
        }
    }

    private static void OnLiftEnter(object sender, MouseEventArgs e) => Lift((FrameworkElement)sender, -4);

    private static void OnLiftLeave(object sender, MouseEventArgs e) => Lift((FrameworkElement)sender, 0);

    private static void Lift(FrameworkElement element, double y)
    {
        var translate = EnsureTranslate(element);
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromSeconds(0.22))
        {
            EasingFunction = s_easeOut,
        });
    }

    // ---------- Botão que afunda no clique ----------

    public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached(
        "Press", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPressChanged));

    public static bool GetPress(DependencyObject d) => (bool)d.GetValue(PressProperty);

    public static void SetPress(DependencyObject d, bool value) => d.SetValue(PressProperty, value);

    private static void OnPressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element || e.NewValue is not true)
        {
            return;
        }

        element.PreviewMouseLeftButtonDown += (_, _) => Scale(element, 0.96, 0.08, s_easeOut);
        element.PreviewMouseLeftButtonUp += (_, _) => Scale(element, 1, 0.32, s_spring);
        element.MouseLeave += (_, _) => Scale(element, 1, 0.2, s_easeOut);
    }

    private static void Scale(UIElement element, double to, double seconds, IEasingFunction easing)
    {
        if (element.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
        {
            if (to >= 1)
            {
                return; // nunca foi apertado
            }

            scale = new ScaleTransform(1, 1);
            element.RenderTransform = scale;
            element.RenderTransformOrigin = new Point(0.5, 0.5);
        }

        var animation = new DoubleAnimation(to, TimeSpan.FromSeconds(seconds)) { EasingFunction = easing };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    // ---------- Apoio ----------

    private static TranslateTransform EnsureTranslate(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform existing && !existing.IsFrozen)
        {
            return existing;
        }

        var translate = new TranslateTransform();
        element.RenderTransform = translate;
        return translate;
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
