using Clarion.Core.IO;
using Clarion.Core.Platform;

namespace Clarion.Core.Cleaning;

/// <summary>
/// Caches das ferramentas de programação. Só entra o que a própria ferramenta baixa ou gera de novo;
/// projetos (e a node_modules deles), configurações e logins ficam de fora.
/// </summary>
/// <remarks>
/// pnpm, Bun e uv não entram: eles ligam os arquivos do cache aos projetos (hard link), então apagar
/// daqui não libera o que um projeto ainda usa, e o tamanho mostrado seria falso. O Gradle também
/// não: um cache pela metade, de uma limpeza cancelada, quebra a próxima compilação.
/// </remarks>
internal sealed class DeveloperCaches(IKnownFolders folders, IFileSystem fileSystem)
{
    private sealed record Editor(string Key, string DisplayName, string Folder, string Process);

    private static readonly Editor[] s_editors =
    [
        new("code", "VS Code", "Code", "Code"),
        new("cursor", "Cursor", "Cursor", "Cursor"),
    ];

    // Editores feitos em Electron. Configurações, extensões e arquivos não salvos ficam em outras
    // pastas (User, Backups), que nunca entram.
    private static readonly string[] s_editorCaches =
        ["Cache", "Code Cache", "GPUCache", "CachedData", "CachedExtensionVSIXs", "logs"];

    /// <summary>As categorias das ferramentas encontradas neste computador.</summary>
    public IEnumerable<CleanupCategory> Build() =>
        Node().Concat(Languages()).Concat(s_editors.Select(ForEditor)).Where(IsInstalled);

    private IEnumerable<CleanupCategory> Node()
    {
        // O npm 6 e anteriores usavam a pasta Roaming, que costuma ficar esquecida.
        string[] npm = [Local("npm-cache"), Path.Combine(folders.RoamingAppData, "npm-cache")];

        yield return new CleanupCategory
        {
            Id = "dev.npm.cache",
            Name = "Cache do npm (Node.js)",
            Description = "Pacotes que o npm já baixou, e os registros dele. Seus projetos e a node_modules de cada um não são tocados.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "npm",
            Targets =
            [
                .. npm.SelectMany(cache => new ScanTarget[]
                {
                    new DirectoryTarget(Path.Combine(cache, "_cacache")),
                    new DirectoryTarget(Path.Combine(cache, "_logs")),
                }),
            ],
        };

        yield return new CleanupCategory
        {
            Id = "dev.npm.npx",
            Name = "Programas usados pelo npx",
            Description = "Cópias dos programas que você já rodou com o npx.",
            Group = CategoryGroup.Programacao,
            ApplicationName = "Node.js",
            BlockingProcesses = ["node"],
            Warning = "Cada programa é baixado de novo na próxima vez que você usar o npx.",
            Targets = [.. npm.SelectMany(cache => Packages(Path.Combine(cache, "_npx"), "package.json"))],
        };

        yield return new CleanupCategory
        {
            Id = "dev.yarn.cache",
            Name = "Cache do Yarn",
            Description = "Pacotes que o Yarn já baixou. Seus projetos não são tocados.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "Yarn",
            Targets = [.. Packages(Local("Yarn", "Cache"), ".yarn-metadata.json")],
        };

        // Do Yarn 2 em diante, um projeto pode usar os pacotes direto daqui, sem node_modules.
        yield return new CleanupCategory
        {
            Id = "dev.yarn.berry",
            Name = "Cache do Yarn 2 ou mais novo",
            Description = "Pacotes que o Yarn guarda num lugar só para todos os projetos.",
            Group = CategoryGroup.Programacao,
            ApplicationName = "Yarn",
            Warning = "Talvez você precise rodar \"yarn install\" de novo em cada projeto.",
            Targets = [new DirectoryTarget(Local("Yarn", "Berry", "cache"))],
        };

        yield return new CleanupCategory
        {
            Id = "dev.electron.cache",
            Name = "Cache do Electron",
            Description = "Versões do Electron já baixadas para criar programas.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "Electron",
            Targets = [new DirectoryTarget(Local("electron", "Cache"))],
        };
    }

    private IEnumerable<CleanupCategory> Languages()
    {
        yield return new CleanupCategory
        {
            Id = "dev.pip.cache",
            Name = "Cache do pip (Python)",
            Description = "Pacotes que o pip já baixou. O que está instalado continua instalado.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "pip",
            Targets = [new DirectoryTarget(Local("pip", "Cache"))],
        };

        yield return new CleanupCategory
        {
            Id = "dev.nuget.cache",
            Name = "Cache do NuGet (.NET)",
            Description = "Consultas e downloads recentes do NuGet.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "NuGet",
            Targets = [new DirectoryTarget(Local("NuGet", "v3-cache"))],
        };

        yield return new CleanupCategory
        {
            Id = "dev.nuget.packages",
            Name = "Pacotes do NuGet (.NET)",
            Description = "Os pacotes que os seus projetos .NET usam, em todas as versões já baixadas.",
            Group = CategoryGroup.Programacao,
            ApplicationName = "NuGet",
            Warning = "Cada projeto .NET baixa os pacotes de novo na próxima compilação.",
            Targets = [.. Packages(Home(".nuget", "packages"), "*.nupkg.sha512")],
        };

        yield return new CleanupCategory
        {
            Id = "dev.cargo.cache",
            Name = "Cache do Cargo (Rust)",
            Description = "Pacotes que o Cargo já baixou, ainda compactados.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "Cargo",
            Targets = [new DirectoryTarget(Home(".cargo", "registry", "cache"))],
        };

        // As pastas do cache têm duas letras ("00" a "ff"). Ao lado fica a "fuzz", com casos de teste
        // que o Go levou tempo para achar e não refaz sozinho.
        yield return new CleanupCategory
        {
            Id = "dev.go.cache",
            Name = "Cache do Go",
            Description = "Partes dos seus programas em Go já compiladas.",
            Group = CategoryGroup.Programacao,
            ApplicationName = "Go",
            Warning = "A próxima compilação de cada projeto em Go vai demorar mais.",
            Targets =
            [
                .. fileSystem.EnumerateDirectories(Local("go-build"))
                    .Where(folder => PathGuard.FileName(folder).Length == 2)
                    .Select(folder => new DirectoryTarget(folder)),
            ],
        };

        yield return new CleanupCategory
        {
            Id = "dev.composer.cache",
            Name = "Cache do Composer (PHP)",
            Description = "Pacotes que o Composer já baixou. Seus projetos e a vendor de cada um não são tocados.",
            Group = CategoryGroup.Programacao,
            SelectedByDefault = true,
            ApplicationName = "Composer",
            Targets = [new DirectoryTarget(Local("Composer", "files")), new DirectoryTarget(Local("Composer", "repo"))],
        };
    }

    private CleanupCategory ForEditor(Editor editor) => new()
    {
        Id = $"dev.{editor.Key}.cache",
        Name = $"Cache do {editor.DisplayName}",
        Description = "Arquivos guardados para abrir mais rápido, e registros. Configurações, extensões e arquivos não salvos ficam.",
        Group = CategoryGroup.Programacao,
        SelectedByDefault = true,
        ApplicationName = editor.DisplayName,
        BlockingProcesses = [editor.Process],
        Targets = [.. s_editorCaches.Select(name => new DirectoryTarget(Path.Combine(folders.RoamingAppData, editor.Folder, name)))],
    };

    /// <summary>
    /// Uma pasta de pacotes já abertos. A ferramenta confia num pacote enquanto a marca dele existe,
    /// então as marcas saem primeiro: se a limpeza parar no meio, o que ficou pela metade é baixado
    /// de novo em vez de ser usado incompleto.
    /// </summary>
    private static IEnumerable<ScanTarget> Packages(string folder, string marker) =>
        [new DirectoryTarget(folder, SearchPattern: marker), new DirectoryTarget(folder)];

    private bool IsInstalled(CleanupCategory category) =>
        category.Targets.OfType<DirectoryTarget>().Any(target => fileSystem.DirectoryExists(target.Path));

    private string Local(params string[] path) => Path.Combine([folders.LocalAppData, .. path]);

    private string Home(params string[] path) => Path.Combine([folders.UserProfile, .. path]);
}
