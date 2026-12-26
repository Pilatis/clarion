using Clarion.Core.IO;

namespace Clarion.Core.Duplicates;

/// <summary>
/// Reconhece pastas de projeto (código-fonte). Tirar só alguns arquivos de um projeto deixa
/// aquela cópia incompleta, então o app avisa antes.
/// </summary>
public static class ProjectMarkers
{
    private static readonly string[] s_markerExtensions =
    [
        ".sln", ".slnx", ".csproj", ".vbproj", ".fsproj", ".vcxproj", ".dproj", ".dpr", ".dpk", ".groupproj", ".lpi", ".xcodeproj",
    ];

    private static readonly HashSet<string> s_markerFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "package.json", "pom.xml", "build.gradle", "build.gradle.kts", "Cargo.toml", "go.mod", "pyproject.toml",
        "requirements.txt", "composer.json", "Gemfile", "CMakeLists.txt", "Makefile",
    };

    private static readonly HashSet<string> s_markerFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".svn", ".hg", "__history", "__recovery",
    };

    /// <summary>
    /// Indica se a pasta (ou uma das <paramref name="levels"/> pastas acima dela) parece um projeto.
    /// </summary>
    public static bool LooksLikeProject(IFileSystem fileSystem, string folder, int levels = 3)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        var current = PathGuard.Normalize(folder);
        for (var i = 0; i <= levels && !string.IsNullOrEmpty(current) && !PathGuard.IsRoot(current); i++)
        {
            if (s_markerFolders.Contains(PathGuard.FileName(current)) || IsProjectFolder(fileSystem, current))
            {
                return true;
            }

            current = PathGuard.ParentOf(current);
        }

        return false;
    }

    private static bool IsProjectFolder(IFileSystem fileSystem, string folder)
    {
        try
        {
            if (fileSystem.EnumerateDirectories(folder).Any(d => s_markerFolders.Contains(PathGuard.FileName(d))))
            {
                return true;
            }

            return fileSystem.EnumerateFiles(folder, "*", recursive: false).Take(400).Any(f =>
            {
                var name = PathGuard.FileName(f.FullPath);
                return s_markerFiles.Contains(name) || s_markerExtensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
