using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Limpador.App.ViewModels;
using Limpador.Core.DiskUsage;

namespace Limpador.App.Controls;

/// <summary>
/// Mapa de blocos: cada pasta vira um retângulo com área proporcional ao tamanho.
/// Clicar num bloco executa <see cref="Command"/> com o <see cref="TreemapBlock"/>.
/// </summary>
public sealed class Treemap : FrameworkElement
{
    private const double Gap = 3;
    private const double Radius = 10;

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IEnumerable), typeof(Treemap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(
        nameof(Command), typeof(ICommand), typeof(Treemap));

    private readonly List<(TreemapBlock Block, Rect Rect)> _layout = [];
    private TreemapBlock? _hovered;

    public Treemap()
    {
        ClipToBounds = true;
        System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 250);
    }

    public IEnumerable? Items
    {
        get => (IEnumerable?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Os blocos novos surgem com um fade rápido ao entrar numa pasta.
        var map = (Treemap)d;
        map.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromSeconds(0.35))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        _layout.Clear();
        var blocks = Items?.OfType<TreemapBlock>().Where(b => b.Size > 0).ToList() ?? [];
        if (blocks.Count == 0 || ActualWidth < 10 || ActualHeight < 10)
        {
            return;
        }

        var rects = TreemapLayout.Squarify([.. blocks.Select(b => (double)b.Size)], new TreemapRect(0, 0, ActualWidth, ActualHeight));
        var typeface = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        for (var i = 0; i < blocks.Count; i++)
        {
            var r = rects[i];
            var rect = new Rect(r.X + (Gap / 2), r.Y + (Gap / 2), Math.Max(0, r.Width - Gap), Math.Max(0, r.Height - Gap));
            if (rect.Width < 1 || rect.Height < 1)
            {
                continue;
            }

            var block = blocks[i];
            _layout.Add((block, rect));
            var color = ((SolidColorBrush)ChartPalette.BrushAt(block.ColorIndex)).Color;
            var hovered = ReferenceEquals(block, _hovered);

            var fill = new LinearGradientBrush(
                Color.FromArgb((byte)(hovered ? 120 : 82), color.R, color.G, color.B),
                Color.FromArgb((byte)(hovered ? 70 : 38), color.R, color.G, color.B),
                new Point(0, 0), new Point(1, 1));
            fill.Freeze();
            var stroke = new Pen(new SolidColorBrush(Color.FromArgb((byte)(hovered ? 230 : 120), color.R, color.G, color.B)), hovered ? 1.6 : 1);
            stroke.Freeze();
            var radius = Math.Min(Radius, Math.Min(rect.Width, rect.Height) / 3);
            drawingContext.DrawRoundedRectangle(fill, stroke, rect, radius, radius);

            if (rect.Width < 64 || rect.Height < 34)
            {
                continue;
            }

            var big = rect.Width > 170 && rect.Height > 80;
            var name = new FormattedText(block.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface,
                big ? 15 : 12.5, Brushes.White, dpi)
            {
                MaxTextWidth = Math.Max(1, rect.Width - 22),
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            drawingContext.DrawText(name, new Point(rect.X + 11, rect.Y + 9));

            if (rect.Height >= 52)
            {
                var size = new FormattedText(block.SizeText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface,
                    big ? 22 : 13, new SolidColorBrush(Color.FromArgb(215, 255, 255, 255)), dpi)
                {
                    MaxTextWidth = Math.Max(1, rect.Width - 22),
                    MaxLineCount = 1,
                };
                drawingContext.DrawText(size, new Point(rect.X + 11, rect.Y + 9 + name.Height + 2));
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        ArgumentNullException.ThrowIfNull(e);
        var point = e.GetPosition(this);
        var hit = _layout.FirstOrDefault(l => l.Rect.Contains(point)).Block;
        if (!ReferenceEquals(hit, _hovered))
        {
            _hovered = hit;
            Cursor = hit?.CanOpen == true ? Cursors.Hand : null;
            ToolTip = hit is null ? null : $"{hit.Label}  ·  {hit.SizeText}{(hit.CanOpen ? "\nClique para abrir" : string.Empty)}";
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_hovered is { CanOpen: true } block && Command?.CanExecute(block) == true)
        {
            Command.Execute(block);
        }
    }
}
