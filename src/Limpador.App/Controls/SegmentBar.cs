using System.Collections;
using System.Windows;
using System.Windows.Media;
using Limpador.App.ViewModels;

namespace Limpador.App.Controls;

/// <summary>Barra horizontal dividida em fatias proporcionais (composição do que foi encontrado).</summary>
public sealed class SegmentBar : FrameworkElement
{
    private const double Gap = 3;

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IEnumerable), typeof(SegmentBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(SegmentBar),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty Brush0Property = RegisterBrush(nameof(Brush0));
    public static readonly DependencyProperty Brush1Property = RegisterBrush(nameof(Brush1));
    public static readonly DependencyProperty Brush2Property = RegisterBrush(nameof(Brush2));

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

    public Brush Brush0
    {
        get => (Brush)GetValue(Brush0Property);
        set => SetValue(Brush0Property, value);
    }

    public Brush Brush1
    {
        get => (Brush)GetValue(Brush1Property);
        set => SetValue(Brush1Property, value);
    }

    public Brush Brush2
    {
        get => (Brush)GetValue(Brush2Property);
        set => SetValue(Brush2Property, value);
    }

    /// <summary>Usa as seis cores da paleta de gráficos em vez de Brush0 a Brush2.</summary>
    public static readonly DependencyProperty UsePaletteProperty = DependencyProperty.Register(
        nameof(UsePalette), typeof(bool), typeof(SegmentBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool UsePalette
    {
        get => (bool)GetValue(UsePaletteProperty);
        set => SetValue(UsePaletteProperty, value);
    }

    /// <summary>A cor de uma fatia pela posição dela (repete depois da terceira).</summary>
    public Brush BrushFor(int index) => UsePalette ? ChartPalette.BrushAt(index) : (index % 3) switch
    {
        0 => Brush0,
        1 => Brush1,
        _ => Brush2,
    };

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

            drawingContext.DrawRoundedRectangle(BrushFor(segment.Index), null, new Rect(x, 0, w, height), radius, radius);
            x += w + Gap;
        }
    }

    private static DependencyProperty RegisterBrush(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(SegmentBar),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
}
