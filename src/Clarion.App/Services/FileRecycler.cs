using System.IO;
using System.Runtime.InteropServices;

namespace Clarion.App.Services;

/// <summary>
/// Manda arquivos para a Lixeira do Windows (dá para restaurar depois). Se o Windows
/// não puder usar a Lixeira para um arquivo, ele mesmo avisa antes de apagar de vez.
/// </summary>
public sealed class FileRecycler
{
    private const uint FoDelete = 3;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofWantNukeWarning = 0x4000;

    /// <summary>Retorna true se o arquivo saiu do lugar (foi para a Lixeira).</summary>
    public bool SendToRecycleBin(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var operation = new NativeMethods.ShFileOpStruct
        {
            Function = FoDelete,
            From = path + '\0', // a lista termina com dois nulos; o marshaller põe o segundo
            Flags = FofAllowUndo | FofNoConfirmation | FofSilent | FofWantNukeWarning,
        };

        var result = NativeMethods.SHFileOperation(ref operation);
        return result == 0 && !operation.AnyOperationsAborted && !File.Exists(path);
    }

    /// <summary>Manda uma pasta inteira para a Lixeira. Retorna true se ela saiu do lugar.</summary>
    public bool SendFolderToRecycleBin(string path)
    {
        if (!Directory.Exists(path))
        {
            return false;
        }

        var operation = new NativeMethods.ShFileOpStruct
        {
            Function = FoDelete,
            From = path.TrimEnd('\\') + '\0',
            Flags = FofAllowUndo | FofNoConfirmation | FofSilent | FofWantNukeWarning,
        };

        var result = NativeMethods.SHFileOperation(ref operation);
        return result == 0 && !operation.AnyOperationsAborted && !Directory.Exists(path);
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct ShFileOpStruct
        {
            public IntPtr Window;
            public uint Function;
            public string From;
            public string? To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool AnyOperationsAborted;
            public IntPtr NameMappings;
            public string? ProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        internal static extern int SHFileOperation(ref ShFileOpStruct operation);
    }
}
