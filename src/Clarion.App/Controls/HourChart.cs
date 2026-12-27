using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Clarion.App.Controls;

/// <summary>Como foi uma hora da conexão.</summary>
public enum HourTone
{
    Off,
    Normal,
    Unstable,
    Down,
}

/// <summary>Uma barra: a altura é o ping médio e a cor, como a hora foi.</summary>
public sealed record HourBar(string Label, double Value, HourTone Tone, string Tooltip);

/// <summary>Gráfico das últimas 24 horas, com as barras subindo ao aparecer.</summary>
public sealed class HourChart : FrameworkElement
{
    private const double LabelHeight = 22;

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IReadOnlyList<HourBar>), typeof(HourChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    private static readonly DependencyProperty GrowProperty = DependencyProperty.Register(
        "Grow", typeof(double), typeof(HourChart), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private int _hovered = -1;

    public IReadOnlyList<HourBar>? Items
    {
        get => (IReadOnlyList<HourBar>?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var height = ActualHeight - LabelHeight;
        if (Items is not { Count: > 0 } items || ActualWidth <= 0 || height <= 10)
        {
            return;
        }

        // Fundo invisível para o mouse pegar também o espaço entre as barras.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        var slot = ActualWidth / items.Count;
        var bar = slot * 0.82;
        // Pelo menos 100 ms de escala: um dia calmo aparece baixinho, como deve.
        var max = Math.Max(100, items.Max(i => i.Value));
        var grow = (double)GetValue(GrowProperty);
        var typeface = new Typeface(TryFindResource("TextFont") as FontFamily ?? TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var x = (i * slot) + ((slot - bar) / 2);
            var h = item.Tone switch
            {
                HourTone.Off => 4,
                HourTone.Down => Math.Max(height * 0.55, item.Value / max * height) * grow,
                _ => Math.Max(8, item.Value / max * height * grow),
            };
            var brush = item.Tone switch
            {
                HourTone.Normal => "AccentBrush",
                HourTone.Unstable => "WarningBrush",
                HourTone.Down => "DangerBrush",
                _ => "StrokeStrongBrush",
            };
            drawingContext.PushOpacity(i == _hovered || item.Tone != HourTone.Normal ? 1 : 0.65);
            drawingContext.DrawRoundedRectangle(TryFindResource(brush) as Brush, null, new Rect(x, height - h, bar, h), 4, 4);
            drawingContext.Pop();

            if (i % 6 == 0 || i == items.Count - 1)
            {
                var text = new FormattedText(item.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, 11.5, TryFindResource("TextTertiaryBrush") as Brush, dpi);
                drawingContext.DrawText(text, new Point(Math.Clamp(x + (bar / 2) - (text.Width / 2), 0, ActualWidth - text.Width), height + 7));
            }
        }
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
