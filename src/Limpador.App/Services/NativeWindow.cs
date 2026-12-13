using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Limpador.App.Services;

/// <summary>Ajustes da moldura da janela pelo DWM (barra de título na cor do app e cantos).</summary>
internal static partial class NativeWindow
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwcpRound = 2;

    // COLORREF é 0x00BBGGRR. Mesmas cores do fundo de cada tema, para a barra de título sumir no app.
    private const int DarkCaption = 0x000C0807;  // #07080C
    private const int LightCaption = 0x00F8F4F3; // #F3F4F8

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    public static void ApplyFrame(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
        {
            return;
        }

        var darkValue = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkValue, sizeof(int));

        // No Windows 10 este atributo não existe e a chamada só falha em silêncio.
        var caption = dark ? DarkCaption : LightCaption;
        _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));

        var corner = DwmwcpRound;
        _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));
    }
}
