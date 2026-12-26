using Clarion.Core.IO;

namespace Clarion.Core.Duplicates;

/// <summary>Vários duplicados que estão sempre nas mesmas pastas (uma pasta copiada inteira).</summary>
/// <param name="Folders">As pastas envolvidas, em ordem alfabética.</param>
/// <param name="Groups">Os grupos de arquivos iguais que moram nessas pastas.</param>
public sealed record DuplicateCluster(IReadOnlyList<string> Folders, IReadOnlyList<DuplicateGroup> Groups)
{
    /// <summary>Mais de um arquivo repetido entre as mesmas pastas.</summary>
    public bool IsFolderCopy => Groups.Count > 1;

    public long WastedBytes => Groups.Sum(g => g.WastedBytes);
}

/// <summary>
/// Junta os grupos de duplicados pelas pastas onde estão. Quando a mesma pasta foi copiada
/// para outro lugar, cada arquivo dela vira um grupo; aqui eles voltam a ser uma coisa só
/// ("a pasta Fontes está repetida em Downloads"), para resolver tudo de uma vez.
/// </summary>
public static class DuplicateFolders
{
    /// <param name="groups">Grupos já ordenados por importância (a ordem é mantida).</param>
    public static IReadOnlyList<DuplicateCluster> Cluster(IEnumerable<DuplicateGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var byKey = new Dictionary<string, (List<string> Folders, List<DuplicateGroup> Groups)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var group in groups)
        {
            var folders = FoldersOf(group);

            // Duas cópias na mesma pasta ("foto.jpg" e "foto (1).jpg") não são uma pasta copiada.
            var key = folders.Count < 2 ? "\u0001" + group.Hash + "|" + group.Files[0].Path : string.Join("|", folders);
            if (!byKey.TryGetValue(key, out var entry))
            {
                byKey[key] = entry = (folders, []);
                order.Add(key);
            }

            entry.Groups.Add(group);
        }

        return [.. order.Select(k => new DuplicateCluster(byKey[k].Folders, byKey[k].Groups))];
    }

    /// <summary>Pastas distintas de um grupo, em ordem.</summary>
    public static List<string> FoldersOf(DuplicateGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var folders = group.Files.Select(f => PathGuard.ParentOf(f.Path) ?? f.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Mesmo número de pastas e de arquivos: uma cópia por pasta. Se não, trata como grupo solto.
        return folders.Count == group.Files.Count
            ? [.. folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)]
            : [folders[0]];
    }
}
