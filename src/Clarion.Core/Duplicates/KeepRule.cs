using Clarion.Core.IO;

namespace Clarion.Core.Duplicates;

/// <summary>
/// Escolhe qual cópia fica. A ideia é manter a "original" e sugerir para a Lixeira as que têm
/// cara de cópia: nome com "(1)", "- Cópia", "copy"; arquivos em Downloads, Temp ou na Área de
/// trabalho; e, no empate, fica a mais antiga e com caminho mais curto. É só uma sugestão:
/// a pessoa pode trocar qual fica antes de confirmar.
/// </summary>
public static class KeepRule
{
    private static readonly string[] s_copyMarks = ["(1)", "(2)", "(3)", " - copia", " - cópia", " - copy", "copy of", "cópia de", "copia de", "_copy", "-copy", " copy"];
    private static readonly string[] s_transientFolders = [@"\downloads\", @"\temp\", @"\tmp\", @"\desktop\", @"\área de trabalho\", @"\area de trabalho\", @"\whatsapp\", @"\telegram desktop\"];

    public static DuplicateFile ChooseKeeper(IReadOnlyList<DuplicateFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            throw new ArgumentException("O grupo está vazio.", nameof(files));
        }

        return files
            .OrderBy(Penalty)
            .ThenBy(f => f.LastWriteTimeUtc)
            .ThenBy(f => f.Path.Length)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    /// <summary>Quanto o arquivo "parece cópia". Menor fica.</summary>
    public static int Penalty(DuplicateFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var path = PathGuard.Normalize(file.Path).ToLowerInvariant();
        var name = Path.GetFileNameWithoutExtension(PathGuard.FileName(path));
        var penalty = 0;
        if (s_copyMarks.Any(m => name.Contains(m, StringComparison.Ordinal)))
        {
            penalty += 2;
        }

        if (s_transientFolders.Any(f => path.Contains(f, StringComparison.Ordinal)))
        {
            penalty += 1;
        }

        return penalty;
    }
}
