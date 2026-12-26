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
        return [.. Cluster(groups, g => [.. g.Files.Select(f => f.Path)]).Select(c => new DuplicateCluster(c.Folders, c.Items))];
    }

    /// <summary>
    /// O mesmo agrupamento para qualquer tipo de item (o app usa os seus, que guardam o que o
    /// usuário marcou). <paramref name="paths"/> devolve os caminhos das cópias de cada item.
    /// </summary>
    public static IReadOnlyList<(IReadOnlyList<string> Folders, IReadOnlyList<T> Items)> Cluster<T>(IEnumerable<T> items, Func<T, IReadOnlyList<string>> paths)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(paths);
        var byKey = new Dictionary<string, (List<string> Folders, List<T> Items)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        var loose = 0;
        foreach (var item in items)
        {
            var folders = FoldersOf(paths(item));

            // Duas cópias na mesma pasta ("foto.jpg" e "foto (1).jpg") não são uma pasta copiada.
            var key = folders.Count < 2 ? $"\u0001{loose++}" : string.Join("|", folders);
            if (!byKey.TryGetValue(key, out var entry))
            {
                byKey[key] = entry = (folders, []);
                order.Add(key);
            }

            entry.Items.Add(item);
        }

        return [.. order.Select(k => ((IReadOnlyList<string>)byKey[k].Folders, (IReadOnlyList<T>)byKey[k].Items))];
    }

    /// <summary>Pastas distintas de um grupo, em ordem.</summary>
    public static List<string> FoldersOf(DuplicateGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return FoldersOf([.. group.Files.Select(f => f.Path)]);
    }

    private static List<string> FoldersOf(IReadOnlyList<string> paths)
    {
        var folders = paths.Select(p => PathGuard.ParentOf(p) ?? p).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Mesmo número de pastas e de arquivos: uma cópia por pasta. Se não, trata como grupo solto.
        return folders.Count == paths.Count && folders.Count > 1
            ? [.. folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)]
            : [folders[0]];
    }
}
