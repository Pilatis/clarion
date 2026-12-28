using System.Windows;
using System.Windows.Controls;

namespace Clarion.App.Controls;

/// <summary>
/// Cartões em colunas iguais. Diferente do UniformGrid, cada fileira tem a altura do cartão mais alto
/// dela, e não a do mais alto de todos.
/// </summary>
public sealed class CardGrid : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(CardGrid), new FrameworkPropertyMetadata(2, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(CardGrid), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 800 : availableSize.Width;
        var column = ColumnWidth(width);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(column, double.PositiveInfinity));
        }

        return new Size(width, Walk(null, column));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Walk((child, area) => child.Arrange(area), ColumnWidth(finalSize.Width));
        return finalSize;
    }

    private double ColumnWidth(double width) => Math.Max(0, (width - (Gap * (Columns - 1))) / Math.Max(1, Columns));

    /// <summary>Passa por cada cartão com o lugar dele e devolve a altura total.</summary>
    private double Walk(Action<UIElement, Rect>? place, double column)
    {
        var columns = Math.Max(1, Columns);
        var y = 0.0;
        for (var start = 0; start < InternalChildren.Count; start += columns)
        {
            var row = InternalChildren.Cast<UIElement>().Skip(start).Take(columns).ToList();
            var height = row.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < row.Count; i++)
            {
                place?.Invoke(row[i], new Rect(i * (column + Gap), y, column, height));
            }

            y += height + Gap;
        }

        return Math.Max(0, y - Gap);
    }
}
