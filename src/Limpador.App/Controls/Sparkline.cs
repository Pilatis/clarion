using System.Collections;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;

namespace Limpador.App.Controls;

/// <summary>Gráfico de linha simples com área preenchida, para o histórico de memória.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IEnumerable), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnValuesChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
        nameof(Capacity), typeof(int), typeof(Sparkline),
        new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
        nameof(GridBrush), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThresholdProperty = DependencyProperty.Register(
        nameof(Threshold), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable? Values
    {
        get => (IEnumerable?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Quantos pontos cabem na largura total.</summary>
    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>Preenchimento da área sob a linha. Nulo usa a cor da linha bem transparente.</summary>
    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush GridBrush
    {
        get => (Brush)GetValue(GridBrushProperty);
        set => SetValue(GridBrushProperty, value);
    }

    /// <summary>Linha tracejada do limite da limpeza automática (NaN esconde).</summary>
    public double Threshold
    {
        get => (double)GetValue(ThresholdProperty);
        set => SetValue(ThresholdProperty, value);
    }

    private static void OnValuesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var sparkline = (Sparkline)d;
        if (e.OldValue is INotifyCollectionChanged oldCollection)
        {
            oldCollection.CollectionChanged -= sparkline.OnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newCollection)
        {
            newCollection.CollectionChanged += sparkline.OnCollectionChanged;
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var gridPen = new Pen(GridBrush, 1);
        for (var i = 1; i < 4; i++)
        {
            var y = Math.Round(height * i / 4) + 0.5;
            drawingContext.DrawLine(gridPen, new Point(0, y), new Point(width, y));
        }

        var max = Maximum <= 0 ? 100 : Maximum;
        if (!double.IsNaN(Threshold))
        {
            var y = height - (Math.Clamp(Threshold / max, 0, 1) * height);
            var thresholdPen = new Pen(Stroke, 1) { DashStyle = new DashStyle([4, 4], 0) };
            drawingContext.PushOpacity(0.6);
            drawingContext.DrawLine(thresholdPen, new Point(0, y), new Point(width, y));
            drawingContext.Pop();
        }

        var values = Values?.Cast<object>().Select(Convert.ToDouble).ToList() ?? [];
        if (values.Count < 2)
        {
            return;
        }

        var capacity = Math.Max(Capacity, values.Count);
        var step = width / (capacity - 1);
        var offset = (capacity - values.Count) * step;
        var points = values
            .Select((v, i) => new Point(offset + (i * step), height - (Math.Clamp(v / max, 0, 1) * (height - 2)) - 1))
            .ToList();

        var line = new StreamGeometry();
        using (var context = line.Open())
        {
            context.BeginFigure(points[0], isFilled: false, isClosed: false);
            context.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
        }

        line.Freeze();

        var area = new StreamGeometry();
        using (var context = area.Open())
        {
            context.BeginFigure(new Point(points[0].X, height), isFilled: true, isClosed: true);
            context.PolyLineTo([.. points, new Point(points[^1].X, height)], isStroked: false, isSmoothJoin: true);
        }

        area.Freeze();

        var fill = Fill;
        if (fill is null)
        {
            fill = Stroke.Clone();
            fill.Opacity = 0.14;
            fill.Freeze();
        }

        drawingContext.DrawGeometry(fill, null, area);
        drawingContext.DrawGeometry(null, new Pen(Stroke, 2.5) { LineJoin = PenLineJoin.Round }, line);
    }
}
