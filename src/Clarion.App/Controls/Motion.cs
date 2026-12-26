using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Clarion.Core.Formatting;

namespace Clarion.App.Controls;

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

    // ---------- Aparece com fade e leve subida sempre que fica visível ----------

    /// <summary>
    /// Toda vez que o elemento passa a aparecer (troca de estado: carregando, resultado, vazio),
    /// ele entra com fade e uma subida curta, em vez de surgir de repente.
    /// </summary>
    public static readonly DependencyProperty RevealProperty = DependencyProperty.RegisterAttached(
        "Reveal", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnRevealChanged));

    public static bool GetReveal(DependencyObject d) => (bool)d.GetValue(RevealProperty);

    public static void SetReveal(DependencyObject d, bool value) => d.SetValue(RevealProperty, value);

    private static void OnRevealChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && e.NewValue is true)
        {
            element.IsVisibleChanged += (_, args) =>
            {
                if (args.NewValue is true)
                {
                    PlayReveal(element);
                }
            };
        }
    }

    private static void PlayReveal(FrameworkElement element)
    {
        if (!Animated)
        {
            return;
        }

        var translate = EnsureTranslate(element);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.3)) { EasingFunction = s_easeOut });
        translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromSeconds(0.42)) { EasingFunction = s_easeOut });
    }

    // ---------- Janela/cartão que abre com um "pop" ----------

    /// <summary>Para diálogos e painéis por cima da página: entra com fade e cresce de leve, com mola.</summary>
    public static readonly DependencyProperty PopInProperty = DependencyProperty.RegisterAttached(
        "PopIn", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPopInChanged));

    public static bool GetPopIn(DependencyObject d) => (bool)d.GetValue(PopInProperty);

    public static void SetPopIn(DependencyObject d, bool value) => d.SetValue(PopInProperty, value);

    private static void OnPopInChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
        {
            return;
        }

        void Play()
        {
            if (!Animated)
            {
                return;
            }

            var scale = new ScaleTransform(0.94, 0.94);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale;
            var grow = new DoubleAnimation(0.94, 1, TimeSpan.FromSeconds(0.38)) { EasingFunction = s_spring };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.22)));
        }

        element.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true)
            {
                Play();
            }
        };
    }

    /// <summary>Fundo escurecido de diálogos: só fade.</summary>
    public static readonly DependencyProperty FadeProperty = DependencyProperty.RegisterAttached(
        "Fade", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnFadeChanged));

    public static bool GetFade(DependencyObject d) => (bool)d.GetValue(FadeProperty);

    public static void SetFade(DependencyObject d, bool value) => d.SetValue(FadeProperty, value);

    private static void OnFadeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UIElement element && e.NewValue is true)
        {
            element.IsVisibleChanged += (_, args) =>
            {
                if (args.NewValue is true && Animated)
                {
                    element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2)));
                }
            };
        }
    }

    // ---------- Linhas de lista entrando em cascata ----------

    /// <summary>
    /// Numa lista, quando os itens chegam (primeira carga, novo filtro), as linhas visíveis entram em
    /// cascata. Ao rolar, as linhas novas não animam, para a rolagem continuar leve.
    /// </summary>
    public static readonly DependencyProperty StaggerProperty = DependencyProperty.RegisterAttached(
        "Stagger", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnStaggerChanged));

    public static bool GetStagger(DependencyObject d) => (bool)d.GetValue(StaggerProperty);

    public static void SetStagger(DependencyObject d, bool value) => d.SetValue(StaggerProperty, value);

    private static void OnStaggerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list || e.NewValue is not true)
        {
            return;
        }

        var pending = false;
        void Schedule()
        {
            if (pending || !Animated)
            {
                return;
            }

            pending = true;
            list.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                pending = false;
                var shown = 0;
                for (var i = 0; i < list.Items.Count && shown < 14; i++)
                {
                    if (list.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement row || !row.IsVisible)
                    {
                        continue;
                    }

                    var delay = TimeSpan.FromMilliseconds(28 * shown++);
                    var translate = EnsureTranslate(row);
                    row.Opacity = 0;
                    row.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.28)) { BeginTime = delay, EasingFunction = s_easeOut });
                    translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromSeconds(0.36)) { BeginTime = delay, EasingFunction = s_easeOut });
                }
            });
        }

        list.Loaded += (_, _) => Schedule();
        list.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true)
            {
                Schedule();
            }
        };
        ((System.Collections.Specialized.INotifyCollectionChanged)list.Items).CollectionChanged += (_, args) =>
        {
            // Reset (troca de filtro ou lista nova) ou o primeiro lote de itens.
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset
                || (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add && list.Items.Count <= (args.NewItems?.Count ?? 0) + 1))
            {
                Schedule();
            }
        };
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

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
