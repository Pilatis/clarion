using System.Windows;

namespace Clarion.App.Controls;

/// <summary>
/// Liga o que só interessa com a tela à vista. Fechar a janela para a bandeja esconde a tela sem
/// descarregar, então esperar o Unloaded deixaria as leituras rodando o dia inteiro.
/// </summary>
internal static class WhileVisible
{
    /// <param name="view">A tela. O DataContext dela é quem recebe o aviso.</param>
    /// <param name="start">Apareceu.</param>
    /// <param name="stop">Sumiu: trocou de página, ou a janela foi para a bandeja.</param>
    public static void Run<T>(FrameworkElement view, Action<T> start, Action<T> stop)
        where T : class
    {
        T? active = null;

        void Follow(bool visible)
        {
            if (visible && active is null && view.DataContext is T model)
            {
                active = model;
                start(model);
            }
            else if (!visible && active is { } current)
            {
                active = null;
                stop(current);
            }
        }

        view.IsVisibleChanged += (_, _) => Follow(view.IsVisible);
        view.Loaded += (_, _) => Follow(view.IsVisible);
        view.Unloaded += (_, _) => Follow(false);
    }
}
