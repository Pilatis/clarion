using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Clarion.App.Controls;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

/// <summary>
/// A parte visual do tour: move o destaque, faz a Clari voar até perto do que está sendo
/// mostrado (num arco, deixando um rastro de brilhos), troca a expressão dela ao chegar,
/// faz o balão aparecer e "digita" a fala enquanto a boca dela mexe.
/// </summary>
public partial class TourOverlay : UserControl
{
    private const double Edge = 18;
    private const double Gap = 22;
    private const double FlySeconds = 0.75;

    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private TourViewModel? _tour;
    private string _fullText = string.Empty;
    private int _typed;
    private int _shown = -1;

    // Voo da Clari
    private Point _clariPos;
    private Point _flyFrom;
    private Point _flyTo;
    private double _sizeFrom;
    private double _sizeTo;
    private double _flyAge = FlySeconds;
    private TimeSpan _lastFrame;
    private bool _flying;
    private Action? _onLanded;

    public TourOverlay()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        _typing.Tick += OnTypingTick;
        PreviewKeyDown += OnKey;
        SizeChanged += (_, _) =>
        {
            if (_tour?.IsOpen == true && !_flying)
            {
                Show(_tour.Version, fly: false);
            }
        };
    }

    private static bool Animated => SystemParameters.ClientAreaAnimation;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_tour is not null)
        {
            _tour.PropertyChanged -= OnTourChanged;
        }

        _tour = e.NewValue as TourViewModel;
        if (_tour is not null)
        {
            _tour.PropertyChanged += OnTourChanged;
        }
    }

    private void OnTourChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_tour is null)
        {
            return;
        }

        if (e.PropertyName == nameof(TourViewModel.IsOpen))
        {
            if (_tour.IsOpen)
            {
                Open();
            }
            else
            {
                Close();
            }
        }
        else if (e.PropertyName == nameof(TourViewModel.Version) && _tour.IsOpen)
        {
            Show(_tour.Version, fly: true);
        }
    }

    private void Open()
    {
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 1;
        Root.IsHitTestVisible = true;
        Root.Visibility = Visibility.Visible;
        Backdrop.SetVisible(true);

        // Ela entra voando de baixo, do meio da tela
        Clari.Width = Clari.Height = 170;
        _clariPos = new Point((ActualWidth / 2) - 85, ActualHeight + 40);
        Place(Clari, _clariPos);
        Bubble.Opacity = 0;
        _shown = -1;
        Focus();
        Show(_tour!.Version, fly: true);
    }

    private void Close()
    {
        // Larga os cliques na hora: enquanto some, o tour já não pode ficar na frente do app.
        Root.IsHitTestVisible = false;
        _typing.Stop();
        Clari.IsTalking = false;
        if (_flying)
        {
            CompositionTarget.Rendering -= OnFlyFrame;
            _flying = false;
            _onLanded = null;
            Clari.RenderTransform = Transform.Identity;
        }

        Backdrop.SetVisible(false);
        Bubble.BeginAnimation(OpacityProperty, null);
        Bubble.Opacity = 0;
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(Animated ? 0.3 : 0));
        Root.BeginAnimation(OpacityProperty, fade);

        // Esconde de vez logo depois do fade, sem depender do evento da animação
        var hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.35) };
        hide.Tick += (_, _) =>
        {
            hide.Stop();
            if (_tour?.IsOpen != true)
            {
                Root.Visibility = Visibility.Collapsed;
            }
        };
        hide.Start();

        // Devolve o teclado para a janela
        if (IsKeyboardFocusWithin && Window.GetWindow(this) is { } window)
        {
            window.Focus();
            Keyboard.ClearFocus();
        }
    }

    /// <summary>
    /// Mostra o passo sem deixar um erro sumir em silêncio: se algo falhar, o balão aparece
    /// no meio da tela com a fala, para o tour nunca ficar só com a Clari parada.
    /// </summary>
    private async void Show(int version, bool fly)
    {
        try
        {
            await ShowStepAsync(version, fly);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            System.Diagnostics.Debug.WriteLine($"Tour: {error}");
            if (_tour?.IsOpen == true)
            {
                Backdrop.MoveTo(Rect.Empty);
                Bubble.Measure(new Size(Bubble.Width, double.PositiveInfinity));
                Place(Bubble, new Point((ActualWidth - Bubble.Width) / 2, (ActualHeight - Bubble.DesiredSize.Height) / 2));
                PopBubble();
                StartTyping(_tour.Current.Text);
            }
        }
    }

    private async Task ShowStepAsync(int version, bool fly)
    {
        if (_tour is null)
        {
            return;
        }

        var step = _tour.Current;
        var sameStep = _shown == _tour.Index;

        if (!sameStep)
        {
            _typing.Stop();
            Clari.IsTalking = false;
            Bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.12)));
        }

        // Espera a página nova aparecer e se arrumar antes de medir
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        await Task.Delay(sameStep ? 0 : 160);
        if (_tour.Version != version || !_tour.IsOpen)
        {
            return;
        }

        // Só conta como mostrado depois da espera: se outra chamada passou na frente (abrir o tour
        // muda IsOpen e Version quase juntos), a que sobra ainda precisa fazer o balão aparecer.
        _shown = _tour.Index;

        var hole = FindHole(step.Target);

        Backdrop.MoveTo(hole);

        var size = hole.IsEmpty ? 170.0 : 116.0;
        Bubble.Measure(new Size(Bubble.Width, double.PositiveInfinity));
        var bubbleSize = Bubble.DesiredSize;
        var (clari, bubble) = Layout(hole, size, bubbleSize);
        var pointAngle = hole.IsEmpty
            ? 0
            : Math.Atan2(
                (hole.Y + (hole.Height / 2)) - (clari.Y + (size / 2)),
                (hole.X + (hole.Width / 2)) - (clari.X + (size / 2))) * 180 / Math.PI;

        void Land()
        {
            Clari.Mood = step.Mood;
            Clari.PointAngle = pointAngle;
            if (!sameStep)
            {
                Clari.Burst();
            }

            Place(Bubble, bubble);
            if (sameStep)
            {
                return;
            }

            PopBubble();
            StartTyping(step.Text);
            if (_tour.IsLast)
            {
                Confetti.Trigger++;
            }
        }

        if (fly && !sameStep && Animated)
        {
            Clari.Mood = MascotMood.Happy;
            FlyTo(clari, size, Land);
        }
        else
        {
            Clari.Width = Clari.Height = size;
            _clariPos = clari;
            Place(Clari, clari);
            Land();
        }
    }

    /// <summary>
    /// A área a destacar, em coordenadas do tour. O elemento marcado fica em outra parte da janela
    /// (não dentro do tour), então a conversão é pelo ancestral comum; se ele não estiver na tela,
    /// o passo aparece no meio, sem destaque, em vez de travar.
    /// </summary>
    private Rect FindHole(string? key)
    {
        if (key is null || Tour.Find(key) is not { } target || PresentationSource.FromVisual(target) is null)
        {
            return Rect.Empty;
        }

        try
        {
            var hole = target.TransformToVisual(Root).TransformBounds(new Rect(target.RenderSize));
            hole.Inflate(10, 10);
            hole.Intersect(new Rect(new Point(6, 6), new Size(Math.Max(0, ActualWidth - 12), Math.Max(0, ActualHeight - 12))));
            return hole;
        }
        catch (InvalidOperationException)
        {
            return Rect.Empty;
        }
    }

    /// <summary>Escolhe onde a Clari e o balão ficam: ao lado, abaixo ou acima do destaque.</summary>
    private (Point Clari, Point Bubble) Layout(Rect hole, double size, Size bubble)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        var groupWidth = size + bubble.Width;

        if (hole.IsEmpty)
        {
            // No meio da tela: ela em cima, o balão embaixo
            var total = size + 6 + bubble.Height;
            var top = Math.Max(Edge, (h - total) / 2);
            return (new Point((w - size) / 2, top), new Point((w - bubble.Width) / 2, top + size + 6));
        }

        var cy = hole.Y + (hole.Height / 2);
        var cx = hole.X + (hole.Width / 2);

        if (w - hole.Right - Gap >= groupWidth + Edge)
        {
            // À direita: [destaque] Clari [balão]
            var x = hole.Right + Gap;
            var clariY = ClampY(cy - (size / 2), size);
            return (new Point(x, clariY), new Point(x + size, ClampY(clariY + (size / 2) - (bubble.Height / 2), bubble.Height)));
        }

        if (hole.Left - Gap >= groupWidth + Edge)
        {
            // À esquerda: [balão] Clari [destaque]
            var x = hole.Left - Gap - size;
            var clariY = ClampY(cy - (size / 2), size);
            return (new Point(x, clariY), new Point(x - bubble.Width, ClampY(clariY + (size / 2) - (bubble.Height / 2), bubble.Height)));
        }

        var below = h - hole.Bottom - Gap >= Math.Max(size, bubble.Height) + Edge;
        var groupX = Math.Clamp(cx - (groupWidth / 2), Edge, Math.Max(Edge, w - groupWidth - Edge));
        var y = below ? hole.Bottom + Gap : hole.Top - Gap - Math.Max(size, bubble.Height);
        y = ClampY(y, Math.Max(size, bubble.Height));
        return (new Point(groupX, y), new Point(groupX + size, y + (size / 2) - Math.Min(size / 2, bubble.Height / 2)));
    }

    private double ClampY(double y, double height) => Math.Clamp(y, Edge, Math.Max(Edge, ActualHeight - height - Edge));

    private void FlyTo(Point to, double size, Action landed)
    {
        _flyFrom = _clariPos;
        _flyTo = to;
        _sizeFrom = Clari.Width;
        _sizeTo = size;
        _flyAge = 0;
        _onLanded = landed;
        _lastFrame = TimeSpan.Zero;
        if (!_flying)
        {
            _flying = true;
            CompositionTarget.Rendering += OnFlyFrame;
        }
    }

    private void OnFlyFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame)
        {
            return;
        }

        var dt = _lastFrame == TimeSpan.Zero ? 0 : Math.Min(0.05, (now - _lastFrame).TotalSeconds);
        _lastFrame = now;
        _flyAge = Math.Min(FlySeconds, _flyAge + dt);
        var t = _flyAge / FlySeconds;
        var eased = t < 0.5 ? 2 * t * t : 1 - (Math.Pow((-2 * t) + 2, 2) / 2);

        // Arco: sobe no meio do caminho, proporcional à distância
        var distance = (_flyTo - _flyFrom).Length;
        var lift = Math.Min(120, distance * 0.25) * Math.Sin(Math.PI * t);
        var size = _sizeFrom + ((_sizeTo - _sizeFrom) * eased);
        _clariPos = new Point(
            _flyFrom.X + ((_flyTo.X - _flyFrom.X) * eased),
            _flyFrom.Y + ((_flyTo.Y - _flyFrom.Y) * eased) - lift);
        Clari.Width = Clari.Height = size;
        Place(Clari, _clariPos);

        // Inclina na direção do voo e deixa um rastro de brilhos
        Clari.RenderTransformOrigin = new Point(0.5, 0.5);
        Clari.RenderTransform = new RotateTransform(Math.Sin(Math.PI * t) * Math.Sign(_flyTo.X - _flyFrom.X) * 12);
        if (t < 0.95)
        {
            Backdrop.AddTrail(new Point(_clariPos.X + (size / 2), _clariPos.Y + (size * 0.75)));
        }

        if (t >= 1)
        {
            CompositionTarget.Rendering -= OnFlyFrame;
            _flying = false;
            Clari.RenderTransform = Transform.Identity;
            var landed = _onLanded;
            _onLanded = null;
            landed?.Invoke();
        }
    }

    private void PopBubble()
    {
        var scale = (ScaleTransform)Bubble.RenderTransform;
        var duration = TimeSpan.FromSeconds(Animated ? 0.35 : 0);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, duration) { EasingFunction = ease });
        Bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(Animated ? 0.2 : 0)));
    }

    private void StartTyping(string text)
    {
        _fullText = text;
        _typed = 0;
        Typed.Text = string.Empty;
        if (!Animated)
        {
            Typed.Text = text;
            return;
        }

        Clari.IsTalking = true;
        _typing.Start();
    }

    private void OnTypingTick(object? sender, EventArgs e)
    {
        _typed = Math.Min(_fullText.Length, _typed + 2);
        Typed.Text = _fullText[.._typed];
        if (_typed >= _fullText.Length)
        {
            FinishTyping();
        }
    }

    private void FinishTyping()
    {
        _typing.Stop();
        Typed.Text = _fullText;
        Clari.IsTalking = false;
    }

    // Clicar no balão mostra o texto inteiro de uma vez
    private void OnBubbleClick(object sender, MouseButtonEventArgs e)
    {
        if (_typing.IsEnabled)
        {
            FinishTyping();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_tour?.IsOpen != true)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                _tour.CloseCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Right:
            case Key.Enter:
                if (_typing.IsEnabled)
                {
                    FinishTyping();
                }
                else if (!_tour.IsLast)
                {
                    _tour.NextCommand.Execute(null);
                }

                e.Handled = true;
                break;
            case Key.Left:
                if (_tour.CanGoBack)
                {
                    _tour.BackCommand.Execute(null);
                }

                e.Handled = true;
                break;
        }
    }

    private static void Place(UIElement element, Point at)
    {
        Canvas.SetLeft(element, at.X);
        Canvas.SetTop(element, at.Y);
    }
}
