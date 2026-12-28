using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>Desenhos de linha usados nas páginas Conexão e PC lento.</summary>
public enum LineIconKind
{
    Wifi,
    Computer,
    Router,
    Tower,
    Globe,
    Check,
    Warning,
    Bolt,
    Refresh,
    Shield,
    Undo,
    Game,
    Wrench,
    Copy,
    Pulse,
    Cross,
    Download,
    Chip,
    Memory,
    Disk,
    Power,
    Rocket,
}

/// <summary>Um ícone de linha desenhado em código, na cor pedida, que fica nítido em qualquer tamanho.</summary>
public sealed class LineIcon : FrameworkElement
{
    private const string Circle = "M12 3A9 9 0 1 1 12 21A9 9 0 1 1 12 3Z";

    private static readonly Dictionary<LineIconKind, Geometry> s_shapes = new()
    {
        [LineIconKind.Wifi] = Shape("M2.5 9A14 14 0 0 1 21.5 9M5.8 12.5A9 9 0 0 1 18.2 12.5M9 16A4.3 4.3 0 0 1 15 16M12 19.4L12 19.5"),
        [LineIconKind.Computer] = Shape("M5 4H19A2 2 0 0 1 21 6V14A2 2 0 0 1 19 16H5A2 2 0 0 1 3 14V6A2 2 0 0 1 5 4ZM8 20H16M12 16V20"),
        [LineIconKind.Router] = Shape("M5 13H19A2 2 0 0 1 21 15V18A2 2 0 0 1 19 20H5A2 2 0 0 1 3 18V15A2 2 0 0 1 5 13ZM7 16.5V16.6M11 16.5V16.6M17 13V7M14 6A4.3 4.3 0 0 1 20 6"),
        [LineIconKind.Tower] = Shape("M12 9V21M8 21L12 12L16 21M12 7V7.1M8.5 10A5 5 0 0 1 8.5 3.5M15.5 10A5 5 0 0 0 15.5 3.5"),
        [LineIconKind.Globe] = Shape(Circle + "M3 12H21M12 3C15 6 15 18 12 21M12 3C9 6 9 18 12 21"),
        [LineIconKind.Check] = Shape("M5 12.5L9.5 17L19 7"),
        [LineIconKind.Warning] = Shape("M12 4L3 20H21ZM12 10V14.5M12 17V17.1"),
        [LineIconKind.Bolt] = Shape("M13 3L5 13.5H11L10 21L18 10.5H12Z"),
        [LineIconKind.Refresh] = Shape("M20 11A8 8 0 0 0 5.5 7.5L4 9M4 4V9H9M4 13A8 8 0 0 0 18.5 16.5L20 15M20 20V15H15"),
        [LineIconKind.Shield] = Shape("M12 3L4.5 6V11.5C4.5 16.1 7.6 19.5 12 21C16.4 19.5 19.5 16.1 19.5 11.5V6Z"),
        [LineIconKind.Undo] = Shape("M4 9H14A5.5 5.5 0 0 1 14 20H8M4 9L8 5M4 9L8 13"),
        [LineIconKind.Game] = Shape("M7 7H17A5 5 0 0 1 22 12.5C22 15.5 21 18 19 18C17.2 18 16.7 15.5 15 15.5H9C7.3 15.5 6.8 18 5 18C3 18 2 15.5 2 12.5A5 5 0 0 1 7 7ZM8 10V13M6.5 11.5H9.5M16 10.5V10.6M18 12.5V12.6"),
        [LineIconKind.Wrench] = Shape("M15 4A5 5 0 0 0 10.5 11L4 17.5L6.5 20L13 13.5A5 5 0 0 0 20 9L17 11L14 8Z"),
        [LineIconKind.Copy] = Shape("M10 8H18A2 2 0 0 1 20 10V18A2 2 0 0 1 18 20H10A2 2 0 0 1 8 18V10A2 2 0 0 1 10 8ZM16 8V4H4V16H8"),
        [LineIconKind.Pulse] = Shape("M3 12H7L10 4L14 20L17 12H21"),
        [LineIconKind.Cross] = Shape("M6 6L18 18M18 6L6 18"),
        [LineIconKind.Download] = Shape("M12 4V18M6 12L12 18L18 12"),
        [LineIconKind.Chip] = Shape("M8 6H16A2 2 0 0 1 18 8V16A2 2 0 0 1 16 18H8A2 2 0 0 1 6 16V8A2 2 0 0 1 8 6ZM10 10H14V14H10ZM9 6V3M15 6V3M9 21V18M15 21V18M6 9H3M6 15H3M21 9H18M21 15H18"),
        [LineIconKind.Memory] = Shape("M4 7H20A1 1 0 0 1 21 8V16H3V8A1 1 0 0 1 4 7ZM7 10.5V12.5M12 10.5V12.5M17 10.5V12.5M6 16V19M10 16V19M14 16V19M18 16V19"),
        [LineIconKind.Disk] = Shape("M6 5H18L21 14V18A2 2 0 0 1 19 20H5A2 2 0 0 1 3 18V14ZM3 14H21M16.5 17V17.1M13 17V17.1"),
        [LineIconKind.Power] = Shape("M12 3V11M7 6.5A7.5 7.5 0 1 0 17 6.5"),
        [LineIconKind.Rocket] = Shape("M12 3C15.5 5.5 16.5 9.5 15.5 15H8.5C7.5 9.5 8.5 5.5 12 3ZM12 9V9.1M8.3 12L5 15.5V19L8.8 16.5M15.7 12L19 15.5V19L15.2 16.5M12 18V21"),
    };

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(LineIconKind), typeof(LineIcon), new FrameworkPropertyMetadata(LineIconKind.Wifi, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(LineIcon), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public LineIcon()
    {
        Width = 19;
        Height = 19;
        IsHitTestVisible = false;
    }

    public LineIconKind Kind
    {
        get => (LineIconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext) =>
        Draw(drawingContext, Kind, Stroke, new Rect(0, 0, ActualWidth, ActualHeight));

    /// <summary>Desenha o ícone dentro de um retângulo, para outros controles reaproveitarem.</summary>
    internal static void Draw(DrawingContext context, LineIconKind kind, Brush stroke, Rect area)
    {
        ArgumentNullException.ThrowIfNull(context);
        var scale = Math.Min(area.Width, area.Height) / 24;
        if (scale <= 0)
        {
            return;
        }

        var pen = new Pen(stroke, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        context.PushTransform(new MatrixTransform(scale, 0, 0, scale, area.X, area.Y));
        context.DrawGeometry(null, pen, s_shapes[kind]);
        context.Pop();
    }

    private static Geometry Shape(string data)
    {
        var shape = Geometry.Parse(data);
        shape.Freeze();
        return shape;
    }
}
