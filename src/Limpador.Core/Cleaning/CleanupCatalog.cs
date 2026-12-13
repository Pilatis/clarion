using Limpador.Core.IO;
using Limpador.Core.Platform;

namespace Limpador.Core.Cleaning;

/// <summary>
/// Monta a lista de categorias de limpeza do Windows e dos navegadores instalados.
/// Perfis de navegador são descobertos no momento da análise.
/// </summary>
public sealed class CleanupCatalog(IKnownFolders folders, IFileSystem fileSystem)
{
    private static readonly TimeSpan s_tempMinimumAge = TimeSpan.FromHours(24);

    private sealed record ChromiumBrowser(string Key, string DisplayName, string Process, string[] UserDataPath);

    private static readonly ChromiumBrowser[] s_chromiumBrowsers =
    [
        new("chrome", "Google Chrome", "chrome", ["Google", "Chrome", "User Data"]),
        new("edge", "Microsoft Edge", "msedge", ["Microsoft", "Edge", "User Data"]),
        new("brave", "Brave", "brave", ["BraveSoftware", "Brave-Browser", "User Data"]),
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

        categories.AddRange(BuildFirefox());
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

        yield return new CleanupCategory
        {
            Id = $"browser.{browser.Key}.cache",
            Name = $"Cache do {browser.DisplayName}",
            Description = "Imagens e arquivos de sites guardados para abrir mais rápido. O navegador baixa de novo quando precisar.",
            Group = CategoryGroup.Navegadores,
            SelectedByDefault = true,
            ApplicationName = browser.DisplayName,
            BlockingProcesses = [browser.Process],
            Targets =
            [
                .. profiles.SelectMany(profile => new ScanTarget[]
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
            Id = $"browser.{browser.Key}.history",
            Name = $"Histórico do {browser.DisplayName}",
            Description = "Lista de sites visitados e downloads. Favoritos e senhas não são tocados.",
            Group = CategoryGroup.Navegadores,
            SelectedByDefault = false,
            ApplicationName = browser.DisplayName,
            BlockingProcesses = [browser.Process],
            Warning = "O histórico de sites visitados será apagado.",
            Targets =
            [
                .. profiles.SelectMany(profile => new ScanTarget[]
                {
                    new FileTarget(Path.Combine(profile, "History")),
                    new FileTarget(Path.Combine(profile, "History-journal")),
                    new FileTarget(Path.Combine(profile, "Visited Links")),
                }),
            ],
        };

        yield return new CleanupCategory
        {
            Id = $"browser.{browser.Key}.cookies",
            Name = $"Cookies do {browser.DisplayName}",
            Description = "Dados que os sites guardam para lembrar de você.",
            Group = CategoryGroup.Navegadores,
            SelectedByDefault = false,
            ApplicationName = browser.DisplayName,
            BlockingProcesses = [browser.Process],
            Warning = "Você será desconectado dos sites em que estiver logado.",
            Targets =
            [
                .. profiles.SelectMany(profile => new ScanTarget[]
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

    private static bool IsChromiumProfile(string directory)
    {
        var name = Path.GetFileName(PathGuard.Normalize(directory).Replace('\\', Path.DirectorySeparatorChar));
        return name.Equals("Default", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);
    }
}
