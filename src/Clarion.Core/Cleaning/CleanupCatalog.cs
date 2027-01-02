using Clarion.Core.IO;
using Clarion.Core.Platform;

namespace Clarion.Core.Cleaning;

/// <summary>
/// Monta a lista de categorias de limpeza do Windows, dos navegadores e dos programas instalados.
/// Perfis de navegador são descobertos no momento da análise.
/// </summary>
public sealed class CleanupCatalog(IKnownFolders folders, IFileSystem fileSystem)
{
    private static readonly TimeSpan s_tempMinimumAge = TimeSpan.FromHours(24);

    // O que os programas feitos em Chromium guardam só para abrir mais rápido. Dados de conta e
    // mensagens ficam em outras pastas (Local Storage, IndexedDB), que nunca entram.
    private static readonly string[] s_chromiumCaches = ["Cache", "Code Cache", "GPUCache"];

    private sealed record ChromiumBrowser(string Key, string DisplayName, string Process, string[] UserDataPath);

    private sealed record OperaBrowser(string Key, string DisplayName, string Folder);

    private static readonly ChromiumBrowser[] s_chromiumBrowsers =
    [
        new("chrome", "Google Chrome", "chrome", ["Google", "Chrome", "User Data"]),
        new("edge", "Microsoft Edge", "msedge", ["Microsoft", "Edge", "User Data"]),
        new("brave", "Brave", "brave", ["BraveSoftware", "Brave-Browser", "User Data"]),
        new("vivaldi", "Vivaldi", "vivaldi", ["Vivaldi", "User Data"]),
    ];

    private static readonly OperaBrowser[] s_operaBrowsers =
    [
        new("opera", "Opera", "Opera Stable"),
        new("opera-gx", "Opera GX", "Opera GX Stable"),
    ];

    /// <summary>Retorna as categorias disponíveis neste computador.</summary>
    public IReadOnlyList<CleanupCategory> Build()
    {
        var categories = new List<CleanupCategory>
        {
            new()
            {
                Id = "windows.user-temp",
                Name = "Arquivos temporários",
                Description = "Arquivos que programas deixam na sua pasta temporária. Só entram os com mais de 24 horas.",
                Group = CategoryGroup.Windows,
                SelectedByDefault = true,
                Targets = [new DirectoryTarget(folders.UserTemp, MinimumAge: s_tempMinimumAge)],
            },
            new()
            {
                Id = "windows.system-temp",
                Name = "Temporários do Windows",
                Description = "Pasta temporária do próprio Windows. Só entram arquivos com mais de 24 horas.",
                Group = CategoryGroup.Windows,
                SelectedByDefault = true,
                RequiresAdministrator = true,
                Targets = [new DirectoryTarget(Path.Combine(folders.WindowsDirectory, "Temp"), MinimumAge: s_tempMinimumAge)],
            },
            new()
            {
                Id = "windows.recycle-bin",
                Name = "Lixeira",
                Description = "Arquivos que você já mandou para a Lixeira, em todas as unidades.",
                Group = CategoryGroup.Windows,
                SelectedByDefault = true,
                Warning = "Itens apagados da Lixeira não podem ser recuperados.",
                Targets = [new RecycleBinTarget()],
            },
            new()
            {
                Id = "windows.thumbnails",
                Name = "Cache de miniaturas",
                Description = "Miniaturas de fotos e vídeos do Explorador. O Windows recria quando precisar.",
                Group = CategoryGroup.Windows,
                SelectedByDefault = true,
                Targets =
                [
                    new DirectoryTarget(
                        Path.Combine(folders.LocalAppData, "Microsoft", "Windows", "Explorer"),
                        SearchPattern: "thumbcache_*.db",
                        Recursive: false),
                ],
            },
            new()
            {
                Id = "system.error-reports",
                Name = "Relatórios de erro",
                Description = "Relatórios de falha e despejos de memória de programas que travaram.",
                Group = CategoryGroup.Sistema,
                SelectedByDefault = true,
                Targets =
                [
                    new DirectoryTarget(Path.Combine(folders.LocalAppData, "Microsoft", "Windows", "WER")),
                    new DirectoryTarget(Path.Combine(folders.LocalAppData, "CrashDumps")),
                ],
            },
            new()
            {
                Id = "system.windows-update",
                Name = "Cache do Windows Update",
                Description = "Atualizações já baixadas e instaladas. Pode liberar bastante espaço.",
                Group = CategoryGroup.Sistema,
                SelectedByDefault = false,
                RequiresAdministrator = true,
                Warning = "Se uma atualização estiver em andamento, ela será baixada de novo.",
                Targets =
                [
                    new DirectoryTarget(
                        Path.Combine(folders.WindowsDirectory, "SoftwareDistribution", "Download"),
                        MinimumAge: s_tempMinimumAge),
                ],
            },
        };

        foreach (var browser in s_chromiumBrowsers)
        {
            categories.AddRange(BuildChromium(browser));
        }

        foreach (var browser in s_operaBrowsers)
        {
            categories.AddRange(BuildOpera(browser));
        }

        categories.AddRange(BuildFirefox());
        categories.AddRange(BuildApplications());
        categories.AddRange(BuildShaders());
        categories.AddRange(new DeveloperCaches(folders, fileSystem).Build());
        return categories;
    }

    private IEnumerable<CleanupCategory> BuildChromium(ChromiumBrowser browser)
    {
        var userData = Path.Combine([folders.LocalAppData, .. browser.UserDataPath]);
        if (!fileSystem.DirectoryExists(userData))
        {
            yield break;
        }

        var profiles = fileSystem.EnumerateDirectories(userData)
            .Where(IsChromiumProfile)
            .ToList();
        if (profiles.Count == 0)
        {
            yield break;
        }

        foreach (var category in BrowserCategories(browser.Key, browser.DisplayName, browser.Process, profiles, profiles))
        {
            yield return category;
        }
    }

    /// <summary>
    /// O Opera separa os dados (Roaming) do cache (Local). Cada versão usa a própria pasta como perfil
    /// ou uma "Default" dentro dela, então os dois lugares são conferidos.
    /// </summary>
    private IEnumerable<CleanupCategory> BuildOpera(OperaBrowser browser)
    {
        var data = Path.Combine(folders.RoamingAppData, "Opera Software", browser.Folder);
        var cache = Path.Combine(folders.LocalAppData, "Opera Software", browser.Folder);
        if (!fileSystem.DirectoryExists(data) && !fileSystem.DirectoryExists(cache))
        {
            return [];
        }

        string[] dataProfiles = [data, .. fileSystem.EnumerateDirectories(data).Where(IsChromiumProfile)];
        string[] cacheProfiles = [cache, .. fileSystem.EnumerateDirectories(cache).Where(IsChromiumProfile)];
        return BrowserCategories(browser.Key, browser.DisplayName, "opera", [.. cacheProfiles, .. dataProfiles], dataProfiles);
    }

    private static IEnumerable<CleanupCategory> BrowserCategories(
        string key, string displayName, string process, IReadOnlyList<string> cacheProfiles, IReadOnlyList<string> dataProfiles)
    {
        yield return new CleanupCategory
        {
            Id = $"browser.{key}.cache",
            Name = $"Cache do {displayName}",
            Description = "Imagens e arquivos de sites guardados para abrir mais rápido. O navegador baixa de novo quando precisar.",
            Group = CategoryGroup.Navegadores,
            SelectedByDefault = true,
            ApplicationName = displayName,
            BlockingProcesses = [process],
            Targets =
            [
                .. cacheProfiles.SelectMany(profile => new ScanTarget[]
                {
                    new DirectoryTarget(Path.Combine(profile, "Cache")),
                    new DirectoryTarget(Path.Combine(profile, "Code Cache")),
                    new DirectoryTarget(Path.Combine(profile, "GPUCache")),
                    new DirectoryTarget(Path.Combine(profile, "Service Worker", "CacheStorage")),
                }),
            ],
        };

        yield return new CleanupCategory
        {
            Id = $"browser.{key}.history",
            Name = $"Histórico do {displayName}",
            Description = "Lista de sites visitados e downloads. Favoritos e senhas não são tocados.",
            Group = CategoryGroup.Navegadores,
            SelectedByDefault = false,
            ApplicationName = displayName,
            BlockingProcesses = [process],
            Warning = "O histórico de sites visitados será apagado.",
            Targets =
            [
                .. dataProfiles.SelectMany(profile => new ScanTarget[]
                {
                    new FileTarget(Path.Combine(profile, "History")),
                    new FileTarget(Path.Combine(profile, "History-journal")),
                    new FileTarget(Path.Combine(profile, "Visited Links")),
                }),
            ],
        };

        yield return new CleanupCategory
        {
            Id = $"browser.{key}.cookies",
            Name = $"Cookies do {displayName}",
            Description = "Dados que os sites guardam para lembrar de você.",
            Group = CategoryGroup.Navegadores,
            SelectedByDefault = false,
            ApplicationName = displayName,
            BlockingProcesses = [process],
            Warning = "Você será desconectado dos sites em que estiver logado.",
            Targets =
            [
                .. dataProfiles.SelectMany(profile => new ScanTarget[]
                {
                    new FileTarget(Path.Combine(profile, "Network", "Cookies")),
                    new FileTarget(Path.Combine(profile, "Network", "Cookies-journal")),
                }),
            ],
        };
    }

    private IEnumerable<CleanupCategory> BuildFirefox()
    {
        var localProfiles = Path.Combine(folders.LocalAppData, "Mozilla", "Firefox", "Profiles");
        var roamingProfiles = Path.Combine(folders.RoamingAppData, "Mozilla", "Firefox", "Profiles");

        var cacheProfiles = fileSystem.EnumerateDirectories(localProfiles).ToList();
        if (cacheProfiles.Count > 0)
        {
            yield return new CleanupCategory
            {
                Id = "browser.firefox.cache",
                Name = "Cache do Firefox",
                Description = "Imagens e arquivos de sites guardados para abrir mais rápido.",
                Group = CategoryGroup.Navegadores,
                SelectedByDefault = true,
                ApplicationName = "Firefox",
                BlockingProcesses = ["firefox"],
                Targets = [.. cacheProfiles.Select(profile => new DirectoryTarget(Path.Combine(profile, "cache2")))],
            };
        }

        var dataProfiles = fileSystem.EnumerateDirectories(roamingProfiles).ToList();
        if (dataProfiles.Count > 0)
        {
            // O histórico do Firefox fica no mesmo banco que os favoritos (places.sqlite),
            // então só oferecemos cookies, que ficam num arquivo próprio.
            yield return new CleanupCategory
            {
                Id = "browser.firefox.cookies",
                Name = "Cookies do Firefox",
                Description = "Dados que os sites guardam para lembrar de você.",
                Group = CategoryGroup.Navegadores,
                SelectedByDefault = false,
                ApplicationName = "Firefox",
                BlockingProcesses = ["firefox"],
                Warning = "Você será desconectado dos sites em que estiver logado.",
                Targets =
                [
                    .. dataProfiles.SelectMany(profile => new ScanTarget[]
                    {
                        new FileTarget(Path.Combine(profile, "cookies.sqlite")),
                        new FileTarget(Path.Combine(profile, "cookies.sqlite-wal")),
                    }),
                ],
            };
        }
    }

    private IEnumerable<CleanupCategory> BuildApplications()
    {
        var discord = Path.Combine(folders.RoamingAppData, "discord");
        if (fileSystem.DirectoryExists(discord))
        {
            yield return new CleanupCategory
            {
                Id = "app.discord.cache",
                Name = "Cache do Discord",
                Description = "Imagens e vídeos das conversas já vistos. Você continua conectado, e nada some das conversas.",
                Group = CategoryGroup.Programas,
                SelectedByDefault = true,
                ApplicationName = "Discord",
                BlockingProcesses = ["Discord"],
                Targets = [.. ChromiumCaches(discord)],
            };
        }

        // O Teams guarda o login e as preferências ao lado do cache: só as pastas de cache entram.
        var teams = Path.Combine(folders.LocalAppData, "Packages", "MSTeams_8wekyb3d8bbwe", "LocalCache", "Microsoft", "MSTeams", "EBWebView");
        var teamsProfiles = fileSystem.EnumerateDirectories(teams).Where(IsWebViewProfile).ToList();
        if (teamsProfiles.Count > 0)
        {
            yield return new CleanupCategory
            {
                Id = "app.teams.cache",
                Name = "Cache do Teams",
                Description = "Arquivos que o Teams guarda para abrir mais rápido. Conversas e login não são tocados.",
                Group = CategoryGroup.Programas,
                SelectedByDefault = true,
                ApplicationName = "Teams",
                BlockingProcesses = ["ms-teams"],
                Targets = [.. teamsProfiles.SelectMany(ChromiumCaches)],
            };
        }

        // O instalador do site e o da loja usam pastas diferentes.
        string[] spotify =
        [
            Path.Combine(folders.LocalAppData, "Spotify"),
            Path.Combine(folders.LocalAppData, "Packages", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", "LocalCache", "Spotify"),
        ];
        var spotifyFolders = spotify.Where(fileSystem.DirectoryExists).ToList();
        if (spotifyFolders.Count > 0)
        {
            yield return new CleanupCategory
            {
                Id = "app.spotify.cache",
                Name = "Cache do Spotify",
                Description = "Trechos de músicas e capas já tocadas. Listas e curtidas ficam na sua conta.",
                Group = CategoryGroup.Programas,
                SelectedByDefault = false,
                ApplicationName = "Spotify",
                BlockingProcesses = ["Spotify"],
                // As músicas baixadas dividem a pasta com o cache, e não dá para separar por fora.
                Warning = "Músicas baixadas para ouvir sem internet podem precisar ser baixadas de novo.",
                Targets =
                [
                    .. spotifyFolders.SelectMany(folder => new ScanTarget[]
                    {
                        new DirectoryTarget(Path.Combine(folder, "Data")),
                        new DirectoryTarget(Path.Combine(folder, "Storage")),
                    }),
                ],
            };
        }
    }

    private IEnumerable<CleanupCategory> BuildShaders()
    {
        var local = folders.LocalAppData;
        List<string> places =
        [
            Path.Combine(local, "D3DSCache"),
            Path.Combine(local, "NVIDIA", "DXCache"),
            Path.Combine(local, "NVIDIA", "GLCache"),
            Path.Combine(local, "AMD", "DxCache"),
            Path.Combine(local, "AMD", "DxcCache"),
            Path.Combine(local, "AMD", "VkCache"),
        ];
        if (PathGuard.ParentOf(local) is { } appData)
        {
            places.Add(Path.Combine(appData, "LocalLow", "NVIDIA", "PerDriverVersion", "DXCache"));
        }

        var found = places.Where(fileSystem.DirectoryExists).ToList();
        if (found.Count > 0)
        {
            yield return new CleanupCategory
            {
                Id = "system.shaders",
                Name = "Cache da placa de vídeo",
                Description = "Efeitos de jogos já preparados pelo DirectX e pela placa de vídeo. São refeitos quando o jogo abre.",
                Group = CategoryGroup.Sistema,
                SelectedByDefault = false,
                Warning = "Na primeira vez, cada jogo pode demorar mais para abrir e engasgar um pouco.",
                Targets = [.. found.Select(place => new DirectoryTarget(place))],
            };
        }
    }

    private static IEnumerable<ScanTarget> ChromiumCaches(string profile) =>
        s_chromiumCaches.Select(name => new DirectoryTarget(Path.Combine(profile, name)));

    private static bool IsWebViewProfile(string directory)
    {
        var name = PathGuard.FileName(directory);
        return name.Equals("Default", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("WV2Profile_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsChromiumProfile(string directory)
    {
        var name = Path.GetFileName(PathGuard.Normalize(directory).Replace('\\', Path.DirectorySeparatorChar));
        return name.Equals("Default", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);
    }
}
