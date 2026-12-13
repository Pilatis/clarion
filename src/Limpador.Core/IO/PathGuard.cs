namespace Limpador.Core.IO;

/// <summary>
/// Regras de segurança de caminhos. Toda exclusão passa por aqui antes de acontecer.
/// </summary>
public static class PathGuard
{
    private const char Separator = '\\';

    /// <summary>Normaliza separadores e remove a barra final, sem acessar o disco.</summary>
    public static string Normalize(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('/', Separator).Trim();
        while (normalized.Length > 1 && normalized.EndsWith(Separator) && !IsDriveRoot(normalized))
        {
            normalized = normalized[..^1];
        }

        return normalized;
    }

    /// <summary>Indica se <paramref name="path"/> está estritamente dentro de <paramref name="root"/>.</summary>
    public static bool IsWithin(string root, string path)
    {
        var normalizedRoot = Normalize(root);
        var normalizedPath = Normalize(path);

        if (HasTraversal(normalizedPath) || HasTraversal(normalizedRoot))
        {
            return false;
        }

        var prefix = normalizedRoot.EndsWith(Separator) ? normalizedRoot : normalizedRoot + Separator;
        return normalizedPath.Length > prefix.Length
            && normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Uma raiz de limpeza é segura quando não é a raiz de um disco, não tem ".." e
    /// não é igual nem pasta acima de uma pasta protegida (perfil, Documentos, Windows...).
    /// </summary>
    public static bool IsSafeRoot(string root, IEnumerable<string> protectedPaths)
    {
        ArgumentNullException.ThrowIfNull(protectedPaths);
        var normalizedRoot = Normalize(root);

        if (normalizedRoot.Length == 0 || IsDriveRoot(normalizedRoot) || HasTraversal(normalizedRoot))
        {
            return false;
        }

        if (CountSegments(normalizedRoot) < 2)
        {
            return false;
        }

        foreach (var protectedPath in protectedPaths)
        {
            if (string.IsNullOrWhiteSpace(protectedPath))
            {
                continue;
            }

            var normalizedProtected = Normalize(protectedPath);
            if (string.Equals(normalizedRoot, normalizedProtected, StringComparison.OrdinalIgnoreCase)
                || IsWithin(normalizedRoot, normalizedProtected))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Último trecho do caminho no formato do Windows (funciona igual em qualquer sistema).</summary>
    public static string FileName(string path)
    {
        var normalized = Normalize(path);
        if (IsDriveRoot(normalized))
        {
            return string.Empty;
        }

        return normalized[(normalized.LastIndexOf(Separator) + 1)..];
    }

    /// <summary>Pasta que contém o caminho, ou null na raiz. "C:\x" devolve "C:\".</summary>
    public static string? ParentOf(string path)
    {
        var normalized = Normalize(path);
        if (IsDriveRoot(normalized))
        {
            return null;
        }

        var index = normalized.LastIndexOf(Separator);
        if (index < 0)
        {
            return null;
        }

        var parent = normalized[..index];
        return parent.Length == 2 && parent[1] == ':' ? parent + Separator : parent;
    }

    /// <summary>Indica se o caminho é a raiz de uma unidade (ex.: "C:\").</summary>
    public static bool IsRoot(string path) => IsDriveRoot(Normalize(path));

    private static bool IsDriveRoot(string path) =>
        (path.Length == 2 && path[1] == ':') || (path.Length == 3 && path[1] == ':' && path[2] == Separator)
        || path == Separator.ToString();

    private static bool HasTraversal(string path) =>
        path.Split(Separator).Any(segment => segment is ".." or ".");

    private static int CountSegments(string path) =>
        path.Split(Separator, StringSplitOptions.RemoveEmptyEntries).Length;
}
