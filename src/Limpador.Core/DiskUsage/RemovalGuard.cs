using Limpador.Core.IO;

namespace Limpador.Core.DiskUsage;

/// <summary>
/// Decide se um arquivo grande pode ir para a Lixeira pelo app. Arquivos do Windows,
/// de programas instalados e da própria Lixeira ficam de fora, mesmo que sejam enormes.
/// </summary>
public sealed class RemovalGuard
{
    private static readonly string[] s_rootSystemFiles = ["pagefile.sys", "hiberfil.sys", "swapfile.sys", "dumpstack.log", "dumpstack.log.tmp"];
    private static readonly string[] s_systemFolderNames = ["$Recycle.Bin", "System Volume Information", "Recovery", "$WinREAgent", "Config.Msi"];

    private readonly string[] _protectedRoots;

    /// <param name="protectedRoots">Pastas cujo conteúdo nunca sai pelo app (Windows, Arquivos de Programas, ProgramData).</param>
    public RemovalGuard(IEnumerable<string> protectedRoots)
    {
        _protectedRoots = [.. protectedRoots.Where(p => !string.IsNullOrWhiteSpace(p)).Select(PathGuard.Normalize)];
    }

    /// <summary>Retorna null se pode, ou o motivo em português se não pode.</summary>
    public string? WhyBlocked(string path)
    {
        var normalized = PathGuard.Normalize(path);
        var name = PathGuard.FileName(normalized);
        var isAtDriveRoot = PathGuard.ParentOf(normalized) is { } parent && PathGuard.IsRoot(parent);

        if (isAtDriveRoot && s_rootSystemFiles.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return "arquivo do Windows (memória virtual ou hibernação)";
        }

        if (_protectedRoots.Any(r => PathGuard.IsWithin(r, normalized)))
        {
            return "faz parte do Windows ou de um programa instalado";
        }

        var segments = normalized.Split('\\');
        if (segments.Any(s => s_systemFolderNames.Contains(s, StringComparer.OrdinalIgnoreCase)))
        {
            return "pasta de sistema";
        }

        return null;
    }

    public bool CanRemove(string path) => WhyBlocked(path) is null;
}
