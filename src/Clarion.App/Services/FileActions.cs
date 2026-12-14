using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Clarion.Core.DiskUsage;

namespace Clarion.App.Services;

/// <summary>Ações do menu de um arquivo: abrir, mostrar na pasta, propriedades e origem.</summary>
public static partial class FileActions
{
    /// <summary>
    /// Só estes tipos podem ser abertos direto pelo app (no visualizador ou player padrão).
    /// Instaladores, scripts e outros executáveis nunca são abertos daqui, para não rodar nada por engano.
    /// </summary>
    public static bool CanOpen(FileKind kind) => kind is FileKind.Imagem or FileKind.Video or FileKind.Audio or FileKind.Documento;

    public static string OpenText(FileKind kind) => kind switch
    {
        FileKind.Imagem => "Abrir no visualizador de imagens",
        FileKind.Video => "Assistir no player de vídeo",
        FileKind.Audio => "Ouvir no player de áudio",
        FileKind.Documento => "Abrir o documento",
        _ => "Abrir",
    };

    public static void Open(string path, FileKind kind)
    {
        if (CanOpen(kind) && File.Exists(path))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
    }

    /// <summary>Abre o Explorador de Arquivos com o arquivo já selecionado.</summary>
    public static void ShowInFolder(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();

    /// <summary>A janela de Propriedades do Windows para o arquivo.</summary>
    public static void ShowProperties(string path) => Native.SHObjectProperties(IntPtr.Zero, 0x2, path, null);

    public static void CopyPath(string path)
    {
        try
        {
            Clipboard.SetText(path);
        }
        catch (COMException)
        {
            // A área de transferência pode estar ocupada por outro programa por um instante.
        }
    }

    /// <summary>De onde o arquivo foi baixado, pela marca que o Windows grava nos downloads.</summary>
    public static DownloadOrigin? ReadDownloadOrigin(string path)
    {
        try
        {
            var stream = path + ":Zone.Identifier";
            return File.Exists(path) ? FileOrigin.ParseZoneIdentifier(File.ReadAllText(stream)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null; // sem a marca: não veio da internet, ou o disco não guarda essa informação
        }
    }

    private static partial class Native
    {
        [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool SHObjectProperties(IntPtr hwnd, uint shopObjectType, string pszObjectName, string? pszPropertyPage);
    }
}
