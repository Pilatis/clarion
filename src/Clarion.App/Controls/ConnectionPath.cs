using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Clarion.Core.Network;

namespace Clarion.App.Controls;

/// <summary>
/// O caminho da internet: Este PC, Roteador, Operadora e Internet. Pontos de luz correm por cada
/// trecho: devagar e em âmbar onde a conexão engasga, soltos onde está tudo bem.
/// </summary>
public sealed class ConnectionPath : FrameworkElement
{
    private const double NodeSize = 58;
    private const double TagRow = 18;
    private static readonly (LineIconKind Icon, string Name)[] s_nodes =
    [
        (LineIconKind.Computer, "Este PC"), (LineIconKind.Router, "Roteador"), (LineIconKind.Tower, "Operadora"), (LineIconKind.Globe, "Internet"),
    ];

    public static readonly DependencyProperty RouterProperty = State(nameof(Router));
    public static readonly DependencyProperty OperatorProperty = State(nameof(Operator));
    public static readonly DependencyProperty InternetProperty = State(nameof(Internet));
    public static readonly DependencyProperty RouterTextProperty = Text(nameof(RouterText));
    public static readonly DependencyProperty OperatorTextProperty = Text(nameof(OperatorText));
    public static readonly DependencyProperty InternetTextProperty = Text(nameof(InternetText));

    private double _time;
    private TimeSpan _last;
    private bool _running;

    public ConnectionPath()
    {
        Height = 128;
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Run(IsVisible);
        Loaded += (_, _) => Run(IsVisible);
        Unloaded += (_, _) => Run(false);
    }

    public SegmentState Router
    {
        get => (SegmentState)GetValue(RouterProperty);
        set => SetValue(RouterProperty, value);
    }

    public SegmentState Operator
    {
        get => (SegmentState)GetValue(OperatorProperty);
        set => SetValue(OperatorProperty, value);
    }

    public SegmentState Internet
    {
        get => (SegmentState)GetValue(InternetProperty);
        set => SetValue(InternetProperty, value);
    }

    public string RouterText
    {
        get => (string)GetValue(RouterTextProperty);
        set => SetValue(RouterTextProperty, value);
    }

    public string OperatorText
    {
        get => (string)GetValue(OperatorTextProperty);
        set => SetValue(OperatorTextProperty, value);
    }

    public string InternetText
    {
        get => (string)GetValue(InternetTextProperty);
        set => SetValue(InternetTextProperty, value);
    }

    /// <summary>Como a situação de um trecho aparece escrita.</summary>
    public static string Describe(SegmentState state) => state switch
    {
        SegmentState.Good => "Bom",
        SegmentState.Unstable => "Instável",
        SegmentState.Bad => "Ruim",
        SegmentState.NoReply => "Sem resposta",
        SegmentState.Measuring => "Medindo",
        _ => "Não medido",
    };

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var width = ActualWidth;
        if (width < 200)
        {
            return;
        }

        SegmentState[] states = [SegmentState.Good, Router, Operator, Internet];
        string[] details = [string.Empty, RouterText, OperatorText, InternetText];
        var side = Math.Min(64, width * 0.09);
        var step = (width - (2 * side)) / 3;
        var middle = TagRow + (NodeSize / 2) - 4;

        for (var i = 1; i < s_nodes.Length; i++)
        {
            DrawLink(drawingContext, states[i], side + (step * (i - 1)) + (NodeSize / 2) + 8, side + (step * i) - (NodeSize / 2) - 8, middle, i);
        }

        for (var i = 0; i < s_nodes.Length; i++)
        {
            var center = side + (step * i);
            var (line, soft, border) = Colors(states[i]);
            var box = new Rect(center - (NodeSize / 2), middle - (NodeSize / 2), NodeSize, NodeSize);
            drawingContext.DrawRoundedRectangle(soft, new Pen(border, 1), box, 17, 17);
            LineIcon.Draw(drawingContext, s_nodes[i].Icon, line, new Rect(center - 13, middle - 13, 26, 26));

            var name = Write(s_nodes[i].Name, 13.5, FontWeights.SemiBold, Find("TextPrimaryBrush"));
            drawingContext.DrawText(name, new Point(center - (name.Width / 2), middle + (NodeSize / 2) + 8));
            if (!string.IsNullOrEmpty(details[i]))
            {
                var detail = Write(details[i], 12, FontWeights.Normal, Find("TextSecondaryBrush"));
                drawingContext.DrawText(detail, new Point(center - (detail.Width / 2), middle + (NodeSize / 2) + 27));
            }
        }
    }

    private void DrawLink(DrawingContext context, SegmentState state, double from, double to, double y, int index)
    {
        if (to - from < 10)
        {
            return;
        }

        var (line, soft, _) = Colors(state);
        var quiet = state is SegmentState.NotMeasured or SegmentState.NoReply;
        var pen = new Pen(line, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (quiet)
        {
            pen.DashStyle = new DashStyle([0.1, 2.6], 0);
            pen.DashCap = PenLineCap.Round;
        }

        context.PushOpacity(quiet ? 0.55 : 0.5);
        context.DrawLine(pen, new Point(from, y), new Point(to, y));
        context.Pop();

        if (!quiet)
        {
            // Trecho ruim: o ponto anda devagar e engasga no meio do caminho.
            var speed = state switch { SegmentState.Bad => 0.22, SegmentState.Unstable => 0.33, SegmentState.Measuring => 0.7, _ => 0.45 };
            var count = state == SegmentState.Measuring ? 2 : 1;
            for (var i = 0; i < count; i++)
            {
                var t = ((_time * speed) + (index * 0.27) + (i * 0.5)) % 1;
                if (state is SegmentState.Bad or SegmentState.Unstable)
                {
                    t += Math.Sin(t * 6 * Math.PI) * 0.045;
                }

                var x = from + ((to - from) * Math.Clamp(t, 0, 1));
                var fade = Math.Clamp(Math.Min(t, 1 - t) * 8, 0, 1);
                context.PushOpacity(fade * 0.35);
                context.DrawEllipse(line, null, new Point(x, y), 9, 9);
                context.Pop();
                context.PushOpacity(fade);
                context.DrawEllipse(line, null, new Point(x, y), 4.5, 4.5);
                context.Pop();
            }
        }

        var tag = Write(Describe(state), 12, FontWeights.SemiBold, line);
        if (tag.Width + 24 < to - from)
        {
            var center = (from + to) / 2;
            var box = new Rect(center - (tag.Width / 2) - 10, y - 37, tag.Width + 20, 25);
            context.DrawRoundedRectangle(soft, null, box, 8, 8);
            context.DrawText(tag, new Point(box.X + 10, box.Y + ((box.Height - tag.Height) / 2)));
        }
    }

    private (Brush Line, Brush Soft, Brush Border) Colors(SegmentState state) => state switch
    {
        SegmentState.Good => (Find("AccentTextBrush"), Find("AccentSoftBrush"), Find("AccentStrokeBrush")),
        SegmentState.Unstable => (Find("WarningBrush"), Find("WarningSoftBrush"), Find("WarningStrokeBrush")),
        SegmentState.Bad or SegmentState.NoReply => (Find("DangerBrush"), Find("DangerSoftBrush"), Find("DangerStrokeBrush")),
        SegmentState.Measuring => (Find("Accent2TextBrush"), Find("Accent2SoftBrush"), Find("Accent2StrokeBrush")),
        _ => (Find("TextSecondaryBrush"), Find("SurfaceAltBrush"), Find("StrokeStrongBrush")),
    };

    private Brush Find(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private FormattedText Write(string text, double size, FontWeight weight, Brush brush) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(TryFindResource("TextFont") as FontFamily ?? TextElement.GetFontFamily(this), FontStyles.Normal, weight, FontStretches.Normal),
        size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Run(bool value)
    {
        value &= SystemParameters.ClientAreaAnimation;
        if (value == _running)
        {
            return;
        }

        _running = value;
        _last = TimeSpan.Zero;
        if (value)
        {
            CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        // Uns 30 quadros por segundo bastam para os pontos e gastam metade do processador.
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now - _last < TimeSpan.FromMilliseconds(30))
        {
            return;
        }

        _time += _last == TimeSpan.Zero ? 0 : Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        InvalidateVisual();
    }

    private static DependencyProperty State(string name) => DependencyProperty.Register(
        name, typeof(SegmentState), typeof(ConnectionPath), new FrameworkPropertyMetadata(SegmentState.NotMeasured, FrameworkPropertyMetadataOptions.AffectsRender));

    private static DependencyProperty Text(string name) => DependencyProperty.Register(
        name, typeof(string), typeof(ConnectionPath), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));
}
