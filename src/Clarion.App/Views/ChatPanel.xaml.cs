using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Clarion.App.ViewModels;

namespace Clarion.App.Views;

/// <summary>O chat da Clari: abre animado, rola sozinho até a última fala e foca a caixa de texto.</summary>
public partial class ChatPanel : UserControl
{
    private ChatViewModel? _chat;

    public ChatPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_chat is not null)
            {
                _chat.MessageAdded -= OnMessageAdded;
            }

            _chat = e.NewValue as ChatViewModel;
            if (_chat is not null)
            {
                _chat.MessageAdded += OnMessageAdded;
            }
        };
    }

    private void OnMessageAdded(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Scroller.ScrollToEnd());

    private void OnPanelVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _chat?.SetVisible(Panel.IsVisible);
        if (!Panel.IsVisible)
        {
            return;
        }

        var duration = TimeSpan.FromSeconds(SystemParameters.ClientAreaAnimation ? 0.3 : 0);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
        var scale = (ScaleTransform)Panel.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.85, 1, duration) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.85, 1, duration) { EasingFunction = ease });
        Panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(SystemParameters.ClientAreaAnimation ? 0.2 : 0)));
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            InputBox.Focus();
            Scroller.ScrollToEnd();
        });
    }
}
