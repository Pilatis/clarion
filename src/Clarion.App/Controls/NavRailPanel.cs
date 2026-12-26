using System.Windows;
using System.Windows.Controls;

namespace Clarion.App.Controls;

/// <summary>
/// Empilha os itens do trilho lateral e aproxima uns dos outros quando a janela é baixa,
/// para nenhum ficar cortado. Os itens de rodapé (<see cref="DockPanel.DockProperty"/> = Bottom)
/// ficam no pé.
/// </summary>
public sealed class NavRailPanel : Panel
{
    private const double FullItem = 52;
    private const double FullGap = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        var (item, gap) = Slot(availableSize.Height);
        var width = 0.0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, item));
            width = Math.Max(width, child.DesiredSize.Width);
        }

        return new Size(width, (item + gap) * InternalChildren.Count);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (item, gap) = Slot(finalSize.Height);
        var top = gap / 2;
        var bottom = finalSize.Height - (gap / 2) - item;
        foreach (UIElement child in InternalChildren)
        {
            var isFooter = DockPanel.GetDock(child) == Dock.Bottom;
            child.Arrange(new Rect(0, isFooter ? bottom : top, finalSize.Width, item));
            if (isFooter)
            {
                bottom -= item + gap;
            }
            else
            {
                top += item + gap;
            }
        }

        return finalSize;
    }

    private (double Item, double Gap) Slot(double height)
    {
        const double full = FullItem + FullGap;
        var step = Math.Min(full, height / Math.Max(1, InternalChildren.Count));
        var gap = FullGap * step / full;
        return (step - gap, gap);
    }
}
