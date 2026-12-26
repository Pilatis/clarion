using Clarion.Core.IO;

namespace Clarion.Core.Duplicates;

/// <summary>
/// O que a busca de duplicados nunca olha. Arquivos iguais dentro do Windows, de programas,
/// de jogos ou das ferramentas de um projeto (Git, pacotes, compilação) costumam estar repetidos
/// de propósito: cada programa espera achar a sua cópia. Tirar uma delas pode quebrar o programa
/// ou o sistema, então esses arquivos ficam de fora antes mesmo da comparação.
/// </summary>
public static class DuplicateSafety
{
    /// <summary>Pastas do sistema e de programas, em qualquer nível do caminho.</summary>
    private static readonly HashSet<string> s_systemFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program Files", "Program Files (x86)", "ProgramData", "AppData", "WindowsApps", "$Recycle.Bin",
        "$WinREAgent", "$Windows.~BT", "$Windows.~WS", "$SysReset", "System Volume Information", "Recovery",
        "Config.Msi", "MSOCache", "PerfLogs", "Intel", "AMD", "NVIDIA", "OneDriveTemp", "Windows.old",
    };

    /// <summary>Pastas de ferramentas de programação: o conteúdo é gerado e usado por elas.</summary>
    private static readonly HashSet<string> s_toolFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".svn", ".hg", ".vs", ".vscode", ".idea", ".gradle", ".nuget", ".npm", ".cargo", ".rustup", ".m2",
        "node_modules", "bower_components", "packages", "vendor", "venv", ".venv", "__pycache__", "site-packages",
        "bin", "obj", ".next", ".nuxt", "dist-newstyle", ".terraform",
    };

    /// <summary>Jogos e lojas de jogos: os arquivos são verificados pelo próprio jogo.</summary>
    private static readonly HashSet<string> s_gameFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "steamapps", "Steam", "Steam Library", "SteamLibrary", "Epic Games", "My Games", "Riot Games", "GOG Galaxy",
        "GOG Games", "EA Games", "Electronic Arts", "Ubisoft", "Ubisoft Game Launcher", "Battle.net", "XboxGames",
        "Rockstar Games", "Minecraft", ".minecraft",
    };

    /// <summary>Arquivos de programa, driver ou configuração: nunca são "cópias sobrando".</summary>
    private static readonly HashSet<string> s_programExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".dll", ".sys", ".drv", ".ocx", ".cpl", ".scr", ".efi", ".inf", ".cat", ".mui", ".msc", ".mum", ".manifest",
        ".lnk", ".url", ".ini", ".dat", ".db", ".db-wal", ".db-shm", ".sqlite", ".ldb", ".pdb", ".lib", ".so", ".dylib",
        ".pak", ".bundle", ".asar", ".node", ".jar", ".pyd", ".winmd", ".tlb", ".olb", ".ax", ".acm", ".bpl", ".dcp",
        ".cab", ".msp", ".pf", ".etl", ".evtx", ".regtrans-ms", ".blf", ".tmp",
    };

    /// <summary>Programas: só entram quando estão em Downloads ou na Área de Trabalho (instaladores baixados).</summary>
    private static readonly HashSet<string> s_executables = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".vbs",
    };

    private static readonly HashSet<string> s_looseFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Downloads", "Desktop", "Área de Trabalho",
    };

    /// <summary>
    /// Arquivos ocultos, de sistema, que só existem na nuvem (OneDrive "sob demanda") ou que são
    /// links. Ler um arquivo só na nuvem faria o Windows baixá-lo inteiro.
    /// </summary>
    private const FileAttributes SkipAttributes = FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline
        | FileAttributes.ReparsePoint | FileAttributes.Device | (FileAttributes)0x00400000 /* RECALL_ON_DATA_ACCESS */
        | (FileAttributes)0x00040000 /* RECALL_ON_OPEN */;

    /// <summary>
    /// Por que um arquivo fica fora da busca, ou null se pode ser comparado.
    /// </summary>
    /// <param name="path">Caminho completo.</param>
    /// <param name="attributes">Atributos do arquivo.</param>
    /// <param name="windowsFolder">Pasta do Windows (ex.: C:\Windows).</param>
    public static string? WhyExcluded(string path, FileAttributes attributes = FileAttributes.Normal, string? windowsFolder = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = PathGuard.Normalize(path);

        if ((attributes & SkipAttributes) != 0)
        {
            return (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0
                ? "arquivo oculto ou do sistema"
                : "arquivo que está só na nuvem";
        }

        if (!string.IsNullOrWhiteSpace(windowsFolder) && PathGuard.IsWithin(windowsFolder, normalized))
        {
            return "pasta do Windows";
        }

        var segments = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var folders = segments.Length > 1 ? segments[..^1] : [];
        for (var i = 0; i < folders.Length; i++)
        {
            var folder = folders[i];

            // "C:\Windows" e só ele: uma pasta "Windows" dentro de Documentos é do usuário.
            if (i == 1 && folders[0].EndsWith(':') && folder.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                return "pasta do Windows";
            }

            if (s_systemFolders.Contains(folder))
            {
                return "pasta de programas ou do sistema";
            }

            if (s_toolFolders.Contains(folder))
            {
                return "pasta de ferramentas de programação";
            }

            if (s_gameFolders.Contains(folder))
            {
                return "pasta de jogos";
            }
        }

        var name = segments.Length > 0 ? segments[^1] : normalized;
        var dot = name.LastIndexOf('.');
        var extension = dot > 0 ? name[dot..] : string.Empty;
        if (s_programExtensions.Contains(extension) || name.StartsWith("~$", StringComparison.Ordinal))
        {
            return "arquivo de programa ou de configuração";
        }

        if (s_executables.Contains(extension) && !folders.Any(s_looseFolders.Contains))
        {
            return "programa fora de Downloads e da Área de Trabalho";
        }

        return null;
    }

    /// <summary>Atalho: o arquivo pode entrar na comparação.</summary>
    public static bool CanCompare(FileEntry entry, string? windowsFolder = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return WhyExcluded(entry.FullPath, entry.Attributes, windowsFolder) is null;
    }
}
