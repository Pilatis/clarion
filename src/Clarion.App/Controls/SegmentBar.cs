using System.Collections;
using System.Windows;
using System.Windows.Media;
using Clarion.App.ViewModels;

namespace Clarion.App.Controls;

/// <summary>Barra horizontal dividida em fatias proporcionais (composição do que foi encontrado), nas cores da paleta de gráficos.</summary>
public sealed class SegmentBar : FrameworkElement
{
    private const double Gap = 3;

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IEnumerable), typeof(SegmentBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(SegmentBar),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable? Segments
    {
        get => (IEnumerable?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var radius = height / 2;
        drawingContext.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, width, height), radius, radius);

        var segments = Segments?.OfType<GroupSummary>().Where(s => s.Fraction > 0).ToList() ?? [];
        if (segments.Count == 0)
        {
            return;
        }

        var usable = width - (Gap * (segments.Count - 1));
        var x = 0.0;
        foreach (var segment in segments)
        {
            var w = Math.Max(height, usable * segment.Fraction);
            w = Math.Min(w, width - x);
            if (w <= 0)
            {
                break;
            }

            drawingContext.DrawRoundedRectangle(ChartPalette.BrushAt(segment.Index), null, new Rect(x, 0, w, height), radius, radius);
            x += w + Gap;
        }
    }
}
