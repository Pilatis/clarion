using System.Windows;
using Limpador.Core.Settings;
using Microsoft.Win32;

namespace Limpador.App.Services;

/// <summary>Troca entre os temas claro e escuro, seguindo o Windows quando pedido.</summary>
public sealed class ThemeService : IDisposable
{
    private static readonly Uri s_light = new("pack://application:,,,/Limpador;component/Themes/Light.xaml");
    private static readonly Uri s_dark = new("pack://application:,,,/Limpador;component/Themes/Dark.xaml");

    private ThemePreference _preference = ThemePreference.System;

    public ThemeService() => SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

    public bool IsDark { get; private set; }

    public event EventHandler? ThemeChanged;

    public void Apply(ThemePreference preference)
    {
        _preference = preference;
        IsDark = preference switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => SystemUsesDarkTheme(),
        };

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var palette = new ResourceDictionary { Source = IsDark ? s_dark : s_light };
        var existing = dictionaries.FirstOrDefault(IsPalette);
        if (existing is not null)
        {
            dictionaries[dictionaries.IndexOf(existing)] = palette;
        }
        else
        {
            dictionaries.Insert(0, palette);
        }

        foreach (Window window in Application.Current.Windows)
        {
            NativeWindow.ApplyFrame(window, IsDark);
        }

        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Aplica a moldura certa numa janela que acabou de abrir.</summary>
    public void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.SourceInitialized += (_, _) => NativeWindow.ApplyFrame(window, IsDark);
    }

    private static bool IsPalette(ResourceDictionary dictionary)
    {
        var source = dictionary.Source?.OriginalString;
        return source is not null
            && (source.EndsWith("Themes/Light.xaml", StringComparison.OrdinalIgnoreCase)
                || source.EndsWith("Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase));
    }

    private static bool SystemUsesDarkTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && _preference == ThemePreference.System)
        {
            Application.Current.Dispatcher.Invoke(() => Apply(ThemePreference.System));
        }
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
}
