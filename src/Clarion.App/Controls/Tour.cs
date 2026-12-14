using System.Windows;

namespace Clarion.App.Controls;

/// <summary>
/// Marca partes da interface para o tour de boas-vindas: <c>controls:Tour.Key="saude"</c>.
/// O tour procura o elemento pela chave na hora de destacar. As páginas são recriadas a cada
/// navegação, então vale sempre o último elemento carregado com aquela chave.
/// </summary>
public static class Tour
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(Tour), new PropertyMetadata(null, OnKeyChanged));

    private static readonly Dictionary<string, WeakReference<FrameworkElement>> s_targets = new(StringComparer.Ordinal);

    public static string? GetKey(DependencyObject d) => (string?)d.GetValue(KeyProperty);

    public static void SetKey(DependencyObject d, string? value) => d.SetValue(KeyProperty, value);

    /// <summary>O elemento marcado com a chave, se estiver na tela.</summary>
    public static FrameworkElement? Find(string key) =>
        s_targets.TryGetValue(key, out var reference) && reference.TryGetTarget(out var element) && element.IsVisible && element.ActualWidth > 0
            ? element
            : null;

    private static void OnKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not string key)
        {
            return;
        }

        if (element.IsLoaded)
        {
            s_targets[key] = new WeakReference<FrameworkElement>(element);
        }

        element.Loaded += (_, _) => s_targets[key] = new WeakReference<FrameworkElement>(element);
    }
}
