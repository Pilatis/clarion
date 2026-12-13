using Limpador.Core.IO;

namespace Limpador.Core.DiskUsage;

/// <summary>Classifica um arquivo pela extensão.</summary>
public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> s_byExtension = Build();

    public static FileKind Classify(string path)
    {
        var name = PathGuard.FileName(path);
        if (name.Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase)
            || name.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase)
            || name.Equals("swapfile.sys", StringComparison.OrdinalIgnoreCase))
        {
            return FileKind.Sistema;
        }

        var dot = name.LastIndexOf('.');
        return dot > 0 && s_byExtension.TryGetValue(name[dot..], out var kind) ? kind : FileKind.Outro;
    }

    public static string DisplayName(FileKind kind) => kind switch
    {
        FileKind.Video => "Vídeos",
        FileKind.Imagem => "Imagens",
        FileKind.Audio => "Áudio",
        FileKind.Instalador => "Instaladores",
        FileKind.Compactado => "Compactados",
        FileKind.ImagemDeDisco => "Imagens de disco",
        FileKind.Documento => "Documentos",
        FileKind.Sistema => "Sistema",
        _ => "Outros",
    };

    private static Dictionary<string, FileKind> Build()
    {
        var map = new Dictionary<string, FileKind>(StringComparer.OrdinalIgnoreCase);
        void Add(FileKind kind, params string[] extensions)
        {
            foreach (var ext in extensions)
            {
                map["." + ext] = kind;
            }
        }

        Add(FileKind.Video, "mp4", "mkv", "avi", "mov", "wmv", "webm", "flv", "m4v", "mpg", "mpeg", "ts");
        Add(FileKind.Imagem, "jpg", "jpeg", "png", "gif", "bmp", "webp", "heic", "tif", "tiff", "raw", "cr2", "nef", "psd");
        Add(FileKind.Audio, "mp3", "wav", "flac", "aac", "ogg", "m4a", "wma");
        Add(FileKind.Instalador, "exe", "msi", "msix", "appx", "msixbundle", "appxbundle");
        Add(FileKind.Compactado, "zip", "rar", "7z", "tar", "gz", "bz2", "xz", "cab");
        Add(FileKind.ImagemDeDisco, "iso", "img", "vhd", "vhdx", "vmdk", "vdi", "wim", "esd");
        Add(FileKind.Documento, "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "csv", "odt", "epub");
        Add(FileKind.Sistema, "sys", "dll", "etl", "evtx", "dmp", "log", "db", "dat", "pak", "bin");
        return map;
    }
}
