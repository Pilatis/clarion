using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Limpador.App.ViewModels;

namespace Limpador.App.Controls;

/// <summary>Gráfico de barras simples (um valor por dia), com as barras subindo ao aparecer.</summary>
public sealed class BarChart : FrameworkElement
{
    private const double LabelHeight = 20;

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IEnumerable), typeof(BarChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(BarChart),
        new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmptyBrushProperty = DependencyProperty.Register(
        nameof(EmptyBrush), typeof(Brush), typeof(BarChart),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelBrushProperty = DependencyProperty.Register(
        nameof(LabelBrush), typeof(Brush), typeof(BarChart),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty GrowProperty = DependencyProperty.Register(
        "Grow", typeof(double), typeof(BarChart),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly List<(BarPoint Point, Rect Hit)> _hits = [];
    private BarPoint? _hovered;

    public IEnumerable? Items
    {
        get => (IEnumerable?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    public Brush EmptyBrush
    {
        get => (Brush)GetValue(EmptyBrushProperty);
        set => SetValue(EmptyBrushProperty, value);
    }

    public Brush LabelBrush
    {
        get => (Brush)GetValue(LabelBrushProperty);
        set => SetValue(LabelBrushProperty, value);
    }

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((BarChart)d).BeginAnimation(GrowProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.7))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        _hits.Clear();
        var points = Items?.OfType<BarPoint>().ToList() ?? [];
        var chartHeight = ActualHeight - LabelHeight;
        if (points.Count == 0 || ActualWidth <= 0 || chartHeight <= 10)
        {
            return;
        }

        var max = Math.Max(1, points.Max(p => p.Value));
        var slot = ActualWidth / points.Count;
        var barWidth = Math.Max(3, slot * 0.58);
        var grow = (double)GetValue(GrowProperty);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var x = (i * slot) + ((slot - barWidth) / 2);
            var radius = Math.Min(4, barWidth / 2);

            // Trilho bem fraco para os dias sem limpeza, para o ritmo do mês aparecer.
            drawingContext.DrawRoundedRectangle(EmptyBrush, null, new Rect(x, chartHeight - 4, barWidth, 4), 2, 2);

            if (point.Value > 0)
            {
                var height = Math.Max(6, (point.Value / max) * (chartHeight - 4) * grow);
                var brush = ReferenceEquals(point, _hovered) ? Brushes.White : BarBrush;
                drawingContext.DrawRoundedRectangle(brush, null, new Rect(x, chartHeight - height, barWidth, height), radius, radius);
            }

            _hits.Add((point, new Rect(i * slot, 0, slot, ActualHeight)));

            // Rótulo no primeiro, no do meio e no último dia.
            if (i == 0 || i == points.Count - 1 || i == points.Count / 2)
            {
                var text = new FormattedText(point.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, 11, LabelBrush, dpi);
                var tx = Math.Clamp(x + (barWidth / 2) - (text.Width / 2), 0, ActualWidth - text.Width);
                drawingContext.DrawText(text, new Point(tx, chartHeight + 5));
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        ArgumentNullException.ThrowIfNull(e);
        var position = e.GetPosition(this);
        var hit = _hits.FirstOrDefault(h => h.Hit.Contains(position)).Point;
        if (!ReferenceEquals(hit, _hovered))
        {
            _hovered = hit;
            ToolTip = hit?.Tooltip;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = null;
        InvalidateVisual();
    }
}
