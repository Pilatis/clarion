using System.Windows;
using System.Windows.Media;

namespace Clarion.App.Controls;

/// <summary>
/// Um brilho que corre sem parar por cima da parte cheia de uma barra de progresso, para a
/// barra parecer viva mesmo quando a porcentagem demora a mudar.
/// </summary>
public sealed class Shimmer : FrameworkElement
{
    private double _time;
    private TimeSpan _last;
    private bool _running;

    public Shimmer()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => SetRunning(IsVisible && SystemParameters.ClientAreaAnimation);
        Unloaded += (_, _) => SetRunning(false);
    }

    private void SetRunning(bool value)
    {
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
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last)
        {
            return;
        }

        _time += _last == TimeSpan.Zero ? 0 : Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0 || !_running)
        {
            return;
        }

        // Uma faixa de luz a cada 1,6 s, da esquerda para a direita
        const double band = 90;
        var cycle = _time % 1.6 / 1.6;
        var x = -band + (cycle * (w + (band * 2)));
        var light = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(0x80, 255, 255, 255), 0.5),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 1),
            },
        };
        light.Freeze();
        drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        drawingContext.DrawRectangle(light, null, new Rect(x - (band / 2), 0, band, h));
        drawingContext.Pop();
    }
}
