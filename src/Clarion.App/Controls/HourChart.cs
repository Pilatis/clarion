using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clarion.App.Controls;

/// <summary>Como foi uma hora (ou um dia) da conexão.</summary>
public enum HourTone
{
    Off,
    Few,
    Normal,
    Unstable,
    Down,
}

/// <summary>Uma barra: a altura é a medida e a cor, como o período foi.</summary>
public sealed record HourBar(string Label, double Value, HourTone Tone, string Tooltip);

/// <summary>Gráfico de barras do histórico. As barras sobem ao aparecer; clicar (ou usar as setas) escolhe uma.</summary>
public sealed class HourChart : FrameworkElement
{
    private const double LabelHeight = 22;

    /// <summary>Espaço em cima para o valor do topo, que as barras não cobrem.</summary>
    private const double ScaleHeight = 19;

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IReadOnlyList<HourBar>), typeof(HourChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    private static readonly DependencyProperty GrowProperty = DependencyProperty.Register(
        "Grow", typeof(double), typeof(HourChart), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(HourChart), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumTextProperty = DependencyProperty.Register(
        nameof(MaximumText), typeof(string), typeof(HourChart), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex), typeof(int), typeof(HourChart),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    private int _hovered = -1;

    public HourChart()
    {
        Focusable = true;
        Cursor = Cursors.Hand;
    }

    /// <summary>Valor do topo do gráfico.</summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>O valor do topo, escrito na linha de cima.</summary>
    public string MaximumText
    {
        get => (string)GetValue(MaximumTextProperty);
        set => SetValue(MaximumTextProperty, value);
    }

    /// <summary>Barra escolhida; -1 quando nenhuma.</summary>
    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    public IReadOnlyList<HourBar>? Items
    {
        get => (IReadOnlyList<HourBar>?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var height = ActualHeight - LabelHeight - ScaleHeight;
        if (Items is not { Count: > 0 } items || ActualWidth <= 0 || height <= 10)
        {
            return;
        }

        // Fundo invisível para o mouse pegar também o espaço entre as barras.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var slot = ActualWidth / items.Count;
        var bar = slot * 0.82;
        var max = Math.Max(Maximum, double.Epsilon);
        var grow = (double)GetValue(GrowProperty);
        var typeface = new Typeface(TryFindResource("TextFont") as FontFamily ?? TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        drawingContext.PushTransform(new TranslateTransform(0, ScaleHeight));
        var line = new Pen(TryFindResource("StrokeBrush") as Brush, 1);
        drawingContext.DrawLine(line, new Point(0, 0.5), new Point(ActualWidth, 0.5));
        drawingContext.DrawLine(line, new Point(0, Math.Round(height / 2) + 0.5), new Point(ActualWidth, Math.Round(height / 2) + 0.5));
        if (MaximumText.Length > 0)
        {
            drawingContext.DrawText(new FormattedText(MaximumText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, 11.5, TryFindResource("TextTertiaryBrush") as Brush, dpi), new Point(0, -ScaleHeight));
        }

        // 7 dias cabem todos; 24 horas e 30 dias, um a cada 6.
        var every = items.Count <= 12 ? 1 : 6;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var x = (i * slot) + ((slot - bar) / 2);
            var h = item.Tone switch
            {
                HourTone.Off => 4,
                _ => Math.Max(8, Math.Min(1, item.Value / max) * height * grow),
            };
            var brush = item.Tone switch
            {
                HourTone.Normal or HourTone.Few => "AccentBrush",
                HourTone.Unstable => "WarningBrush",
                HourTone.Down => "DangerBrush",
                _ => "StrokeStrongBrush",
            };
            var chosen = i == SelectedIndex;
            if (chosen)
            {
                drawingContext.DrawRoundedRectangle(TryFindResource("SurfaceAltBrush") as Brush, null, new Rect(i * slot, 0, slot, height + LabelHeight), 6, 6);
            }

            drawingContext.PushOpacity(i == _hovered || chosen ? 1 : item.Tone == HourTone.Few ? 0.3 : SelectedIndex >= 0 ? 0.45 : item.Tone == HourTone.Normal ? 0.75 : 1);
            drawingContext.DrawRoundedRectangle(TryFindResource(brush) as Brush, null, new Rect(x, height - h, bar, h), 4, 4);
            drawingContext.Pop();

            // O último sempre tem nome; o vizinho dele não, para um não cobrir o outro.
            if (i == items.Count - 1 || (i % every == 0 && (every == 1 || items.Count - 1 - i >= 3)))
            {
                var text = new FormattedText(item.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, 11.5, TryFindResource("TextTertiaryBrush") as Brush, dpi);
                drawingContext.DrawText(text, new Point(Math.Clamp(x + (bar / 2) - (text.Width / 2), 0, ActualWidth - text.Width), height + 7));
            }
        }

        drawingContext.Pop();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        if (Items is { Count: > 0 } items && ActualWidth > 0)
        {
            Hover(Math.Clamp((int)(e.GetPosition(this).X / (ActualWidth / items.Count)), 0, items.Count - 1));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (_hovered >= 0)
        {
            SelectedIndex = _hovered == SelectedIndex ? -1 : _hovered;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (Items is not { Count: > 0 } items || e.Key is not (Key.Left or Key.Right or Key.Escape))
        {
            return;
        }

        SelectedIndex = e.Key switch
        {
            Key.Escape => -1,
            Key.Left => SelectedIndex < 0 ? items.Count - 1 : Math.Max(0, SelectedIndex - 1),
            _ => SelectedIndex < 0 ? 0 : Math.Min(items.Count - 1, SelectedIndex + 1),
        };
        e.Handled = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hover(-1);
    }

    private void Hover(int index)
    {
        if (index != _hovered)
        {
            _hovered = index;
            ToolTip = index >= 0 ? Items![index].Tooltip : null;
            InvalidateVisual();
        }
    }

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Só sobe quando os dados chegam pela primeira vez; atualizar não pisca.
        if (e.OldValue is null)
        {
            ((HourChart)d).BeginAnimation(GrowProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.8)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }
}
