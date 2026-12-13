using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace Limpador.App.Services;

/// <summary>Ícone e nome amigável de cada executável ("chrome.exe" vira "Google Chrome"), com cache.</summary>
public sealed class AppIconService
{
    private readonly ConcurrentDictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string?> _names = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? GetIcon(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        return _icons.GetOrAdd(path, LoadIcon);
    }

    /// <summary>A descrição do arquivo quando existe; senão o nome do processo.</summary>
    public string GetDisplayName(string processName, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return processName;
        }

        var description = _names.GetOrAdd(path, ReadDescription);
        return string.IsNullOrWhiteSpace(description) ? processName : description;
    }

    private static ImageSource? LoadIcon(string path)
    {
        try
        {
            using var icon = Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null)
            {
                return null;
            }

            var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static string? ReadDescription(string path)
    {
        try
        {
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            // Algumas descrições são genéricas demais para servir de nome.
            return description is null || description.Length > 48 || description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? null
                : description;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
