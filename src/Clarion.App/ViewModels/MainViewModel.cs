using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.Core.QuickActions;

namespace Clarion.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel(
        HomeViewModel home,
        CleanupViewModel cleanup,
        MemoryViewModel memory,
        LargeFilesViewModel largeFiles,
        DuplicatesViewModel duplicates,
        ProgramsViewModel programs,
        DriversViewModel drivers,
        AnalyticsViewModel analytics,
        ProcessesViewModel processes,
        StartupViewModel startup,
        SettingsViewModel settings,
        Services.SettingsService settingsService)
    {
        Home = home;
        Cleanup = cleanup;
        Memory = memory;
        _largeFiles = largeFiles;
        _settings = settings;
        Items =
        [
            new NavItem("inicio", "Início", "", home),
            new NavItem("limpeza", "Limpeza", "", cleanup),
            new NavItem("memoria", "Memória", "", memory),
            new NavItem("arquivos", "Arquivos pesados", "", largeFiles),
            new NavItem("duplicados", "Duplicados", "\uE8C8", duplicates),
            new NavItem("programas", "Programas", "\uE71D", programs),
            new NavItem("analise", "Análise", "", analytics),
            new NavItem("processos", "Processos", "", processes),
            new NavItem("inicializacao", "Inicialização", "", startup),
            new NavItem("drivers", "Drivers", "\uE772", drivers),
            new NavItem("configuracoes", "Configurações", "", settings, IsFooter: true),
        ];
        SelectedItem = Items[0];
        home.NavigateRequested += (_, key) => Navigate(key);
        analytics.NavigateRequested += (_, key) => Navigate(key);
        _commands = BuildCommands();
        Tour = new TourViewModel(settingsService, Navigate, () => RunAsync("analisar-lixo"));
        settings.TourRequested += (_, _) => Tour.Start();
        Chat = new ChatViewModel(
            () => new Clarion.Core.Assistant.ChatContext(
                HealthScore: home.HealthScoreValue > 0 ? home.HealthScoreValue : null,
                MemoryPercent: memory.UsedPercent,
                DiskFreeBytes: home.DiskTotalBytes > 0 ? home.DiskFreeBytes : null,
                DiskTotalBytes: home.DiskTotalBytes > 0 ? home.DiskTotalBytes : null,
                ReclaimableBytes: cleanup.HasResults ? cleanup.SelectedBytes : null,
                Hour: DateTime.Now.Hour),
            RunAsync);
    }

    /// <summary>O chat com a Clari.</summary>
    public ChatViewModel Chat { get; }

    /// <summary>O tour de boas-vindas da Clari.</summary>
    public TourViewModel Tour { get; }

    private readonly LargeFilesViewModel _largeFiles;
    private readonly SettingsViewModel _settings;
    private readonly IReadOnlyList<QuickCommand> _commands;

    public HomeViewModel Home { get; }

    public CleanupViewModel Cleanup { get; }

    public MemoryViewModel Memory { get; }

    public IReadOnlyList<NavItem> Items { get; }

    [ObservableProperty]
    public partial NavItem SelectedItem { get; set; }

    public void Navigate(string key)
    {
        var item = Items.FirstOrDefault(i => i.Key == key);
        if (item is not null)
        {
            SelectedItem = item;
        }
    }

    // ---------- Busca rápida (Ctrl+K) ----------

    [ObservableProperty]
    public partial bool IsPaletteOpen { get; set; }

    [ObservableProperty]
    public partial string PaletteQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial PaletteItem? SelectedResult { get; set; }

    public ObservableCollection<PaletteItem> PaletteResults { get; } = [];

    partial void OnPaletteQueryChanged(string value) => RefreshResults();

    [RelayCommand]
    private void OpenPalette()
    {
        PaletteQuery = string.Empty;
        RefreshResults();
        IsPaletteOpen = true;
    }

    [RelayCommand]
    private void ClosePalette() => IsPaletteOpen = false;

    [RelayCommand]
    private async Task RunSelectedAsync()
    {
        if (SelectedResult is { } item)
        {
            IsPaletteOpen = false;
            await RunAsync(item.Command.Id);
        }
    }

    [RelayCommand]
    private async Task RunItemAsync(PaletteItem? item)
    {
        if (item is not null)
        {
            IsPaletteOpen = false;
            await RunAsync(item.Command.Id);
        }
    }

    /// <summary>Move a seleção da lista (setas do teclado).</summary>
    public void MoveSelection(int delta)
    {
        if (PaletteResults.Count == 0)
        {
            return;
        }

        var index = SelectedResult is null ? -1 : PaletteResults.IndexOf(SelectedResult);
        index = (index + delta + PaletteResults.Count) % PaletteResults.Count;
        SelectedResult = PaletteResults[index];
    }

    [RelayCommand]
    private Task RunByIdAsync(string? id) => id is null ? Task.CompletedTask : RunAsync(id);

    /// <summary>Atalho Ctrl+número: vai para a página daquela posição no trilho.</summary>
    [RelayCommand]
    private void NavigateIndex(string? position)
    {
        if (int.TryParse(position, out var n) && n >= 1 && n <= Items.Count)
        {
            SelectedItem = Items[n - 1];
        }
    }

    /// <summary>Executa um comando pelo id. Também usado pela bandeja.</summary>
    public async Task RunAsync(string id)
    {
        if (id.StartsWith("ir:", StringComparison.Ordinal))
        {
            Navigate(id[3..]);
            return;
        }

        switch (id)
        {
            case "liberar-memoria":
                if (Memory.CleanNowCommand.CanExecute(null))
                {
                    await Memory.CleanNowCommand.ExecuteAsync(null);
                }

                break;
            case "limpeza-rapida":
                await QuickCleanAsync();
                break;
            case "analisar-lixo":
                Navigate("limpeza");
                if (Cleanup.AnalyzeCommand.CanExecute(null))
                {
                    await Cleanup.AnalyzeCommand.ExecuteAsync(null);
                }

                break;
            case "verificar-virus":
                Navigate("inicio");
                if (Home.Protection.ScanQuickCommand.CanExecute(null))
                {
                    await Home.Protection.ScanQuickCommand.ExecuteAsync(null);
                }

                break;
            case "arquivos-pesados":
                Navigate("arquivos");
                if (_largeFiles.ScanCommand.CanExecute(null))
                {
                    await _largeFiles.ScanCommand.ExecuteAsync(null);
                }

                break;
            case "tema":
                _settings.ToggleTheme();
                break;
            case "tour":
                Tour.Start();
                break;
            case "chat":
                await Chat.OpenAsync();
                break;
        }
    }

    /// <summary>
    /// Analisa e já abre a confirmação com a lista do que vai sair. Nada é apagado sem o "sim".
    /// </summary>
    public async Task QuickCleanAsync()
    {
        Navigate("limpeza");
        if (Cleanup.AnalyzeCommand.CanExecute(null))
        {
            await Cleanup.AnalyzeCommand.ExecuteAsync(null);
        }

        if (Cleanup.CleanCommand.CanExecute(null))
        {
            await Cleanup.CleanCommand.ExecuteAsync(null);
        }
    }

    private void RefreshResults()
    {
        PaletteResults.Clear();
        foreach (var command in CommandMatcher.Rank(PaletteQuery, _commands, max: 9))
        {
            PaletteResults.Add(new PaletteItem(command, GlyphFor(command.Id)));
        }

        SelectedResult = PaletteResults.FirstOrDefault();
    }

    private string GlyphFor(string id) => id switch
    {
        "liberar-memoria" => "\uE945",
        "limpeza-rapida" => "\uE74D",
        "analisar-lixo" => "\uE721",
        "verificar-virus" => "\uEA18",
        "arquivos-pesados" => "\uEDA2",
        "tema" => "\uE793",
        "tour" => "\uE897",
        "chat" => "\uE8BD",
        _ => Items.FirstOrDefault(i => "ir:" + i.Key == id)?.Glyph ?? "\uE8A7",
    };

    private List<QuickCommand> BuildCommands()
    {
        List<QuickCommand> list =
        [
            new("limpeza-rapida", "Limpeza rápida", "Ações", "limpar lixo temporarios rapido", "Ctrl+L"),
            new("liberar-memoria", "Liberar memória agora", "Ações", "ram otimizar memoria", "Ctrl+M"),
            new("analisar-lixo", "Analisar lixo", "Ações", "temporarios cache navegador lixeira"),
            new("verificar-virus", "Verificar vírus (rápida)", "Ações", "virus antivirus malware defender protecao ameaca"),
            new("arquivos-pesados", "Analisar arquivos pesados", "Ações", "disco espaco grandes mapa"),
            new("tema", "Alternar tema claro e escuro", "Ações", "tema escuro claro aparencia"),
            new("tour", "Ver o tour da Clari", "Ajuda", "ajuda tutorial boas vindas como usar clari"),
            new("chat", "Conversar com a Clari", "Ajuda", "chat conversa assistente ajuda clari perguntar"),
        ];
        for (var i = 0; i < Items.Count; i++)
        {
            list.Add(new QuickCommand("ir:" + Items[i].Key, $"Ir para {Items[i].Title}", "Páginas", Items[i].Key, $"Ctrl+{i + 1}"));
        }

        return list;
    }
}

/// <summary>Um resultado da busca rápida.</summary>
public sealed record PaletteItem(QuickCommand Command, string Glyph)
{
    public string Title => Command.Title;

    public string Group => Command.Group;

    public string Shortcut => Command.Shortcut;

    public bool HasShortcut => Command.Shortcut.Length > 0;
}
