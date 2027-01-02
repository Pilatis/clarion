using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.Core.Assistant;
using Clarion.Core.QuickActions;

namespace Clarion.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    /// <summary>Comandos que abrem uma tela das Configurações do Windows, como <c>config:display</c>.</summary>
    private const string WindowsSettings = "config:";

    public MainViewModel(
        HomeViewModel home,
        CleanupViewModel cleanup,
        MemoryViewModel memory,
        LargeFilesViewModel largeFiles,
        DuplicatesViewModel duplicates,
        ProgramsViewModel programs,
        DriversViewModel drivers,
        ConnectionViewModel connection,
        HardwareViewModel hardware,
        AnalyticsViewModel analytics,
        ProcessesViewModel processes,
        StartupViewModel startup,
        SettingsViewModel settings,
        Services.SettingsService settingsService,
        Services.PcReader pc)
    {
        Home = home;
        Cleanup = cleanup;
        Memory = memory;
        Connection = connection;
        Hardware = hardware;
        _largeFiles = largeFiles;
        _settings = settings;
        Tools = new ToolsViewModel(Navigate);
        var tools = new NavItem("ferramentas", "Ferramentas", "\uE90F", Tools);
        Items =
        [
            new NavItem("inicio", "Início", "\uE80F", home),
            new NavItem("protecao", "Proteção", "\uEA18", home.Protection),
            new NavItem("limpeza", "Limpeza", "\uE74D", cleanup),
            new NavItem("memoria", "Memória", "\uE9D2", memory),
            new NavItem("conexao", "Conexão", "\uE701", connection),
            tools,
            new NavItem("analise", "Análise", "\uE9D9", analytics),
            new NavItem("configuracoes", "Configurações", "\uE713", settings, IsFooter: true),
        ];
        ToolPages =
        [
            new NavItem("saude", "Saúde do PC", "\uE95E", hardware),
            new NavItem("arquivos", "Arquivos pesados", "\uEDA2", largeFiles),
            new NavItem("duplicados", "Duplicados", "\uE8C8", duplicates),
            new NavItem("programas", "Programas", "\uE71D", programs),
            new NavItem("processos", "Processos", "\uE7F4", processes),
            new NavItem("inicializacao", "Inicialização", "\uE7E8", startup),
            new NavItem("drivers", "Drivers", "\uE772", drivers),
        ];
        _homePages = [new NavItem("lento", "Por que meu PC está lento?", "\uE9D9", home.Slowness)];
        Tools.SetTools(ToolPages, new Dictionary<string, string>
        {
            ["saude"] = "Vida e temperatura dos discos, todas as peças do PC e a ficha técnica.",
            ["arquivos"] = "Mapa do que mais ocupa o disco, com origem de cada arquivo.",
            ["duplicados"] = "Fotos, vídeos e downloads repetidos. Uma cópia sempre fica.",
            ["programas"] = "Desinstala programas e mostra as sobras que ficaram.",
            ["processos"] = "O que está rodando agora e quanto cada um usa.",
            ["inicializacao"] = "O que abre junto com o Windows e deixa o PC lento para ligar.",
            ["drivers"] = "Drivers antigos, sem assinatura ou com problema, e onde atualizar.",
        });
        _tools = tools;
        SelectedItem = Items[0];
        CurrentPage = Items[0];
        home.NavigateRequested += (_, key) => Navigate(key);
        home.Slowness.CommandRequested += async (_, command) => await RunAsync(command);
        hardware.NavigateRequested += (_, key) => Navigate(key);
        analytics.NavigateRequested += (_, key) => Navigate(key);
        _commands = BuildCommands();
        Tour = new TourViewModel(settingsService, Navigate, () => RunAsync("analisar-lixo"));
        settings.TourRequested += (_, _) => Tour.Start();
        Chat = new ChatViewModel(async () => DescribePc(await pc.ReadAsync(FindPages())), RunAsync, pc.Watch);
    }

    private PageFindings FindPages() => new(
        string.IsNullOrWhiteSpace(Home.Protection.Title) ? null : $"{Home.Protection.Title}. {Home.Protection.Detail}".TrimEnd(),
        Connection.HasResult ? $"{Connection.Headline.TrimEnd('.')}." : null);

    private ChatContext DescribePc(PcReading reading) => new(
        HealthScore: Home.HealthScoreValue > 0 ? Home.HealthScoreValue : null,
        MemoryPercent: Memory.UsedPercent,
        DiskFreeBytes: Home.DiskTotalBytes > 0 ? Home.DiskFreeBytes : null,
        DiskTotalBytes: Home.DiskTotalBytes > 0 ? Home.DiskTotalBytes : null,
        ReclaimableBytes: Cleanup.HasResults ? Cleanup.SelectedBytes : null,
        Hour: DateTime.Now.Hour)
    {
        Pc = reading,
    };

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

    public ConnectionViewModel Connection { get; }

    public HardwareViewModel Hardware { get; }

    /// <summary>Itens do menu lateral.</summary>
    public IReadOnlyList<NavItem> Items { get; }

    /// <summary>Páginas que ficam dentro de "Ferramentas".</summary>
    public IReadOnlyList<NavItem> ToolPages { get; }

    public ToolsViewModel Tools { get; }

    /// <summary>Páginas que abrem a partir do Início e não ocupam lugar no menu.</summary>
    private readonly IReadOnlyList<NavItem> _homePages;

    private readonly NavItem _tools;
    private bool _syncing;

    /// <summary>Todas as páginas, na ordem dos atalhos Ctrl+1, Ctrl+2...</summary>
    public IEnumerable<NavItem> AllPages => Items.Where(i => !i.IsFooter && i != _tools).Concat(ToolPages);

    /// <summary>O item marcado no menu lateral (uma ferramenta marca "Ferramentas").</summary>
    [ObservableProperty]
    public partial NavItem SelectedItem { get; set; }

    /// <summary>A página que está na tela.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsToolPage))]
    public partial NavItem CurrentPage { get; set; }

    /// <summary>Está numa ferramenta (mostra a barra para trocar entre elas).</summary>
    public bool IsToolPage => ToolPages.Contains(CurrentPage);

    partial void OnSelectedItemChanged(NavItem value)
    {
        if (!_syncing && value is not null)
        {
            CurrentPage = value;
        }
    }

    public void Navigate(string key)
    {
        var item = Items.Concat(ToolPages).Concat(_homePages).FirstOrDefault(i => i.Key == key);
        if (item is null)
        {
            return;
        }

        CurrentPage = item;
        _syncing = true;
        SelectedItem = ToolPages.Contains(item) ? _tools : _homePages.Contains(item) ? Items[0] : item;
        _syncing = false;
    }

    [RelayCommand]
    private void OpenPage(string? key)
    {
        if (key is not null)
        {
            Navigate(key);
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
        var pages = AllPages.ToList();
        if (int.TryParse(position, out var n) && n >= 1 && n <= pages.Count)
        {
            Navigate(pages[n - 1].Key);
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

        if (id.StartsWith(WindowsSettings, StringComparison.Ordinal))
        {
            Services.ShellLauncher.Open("ms-settings:" + id[WindowsSettings.Length..]);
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
            case "por-que-lento":
                Navigate("lento");
                if (Home.Slowness.MeasureCommand.CanExecute(null))
                {
                    await Home.Slowness.MeasureCommand.ExecuteAsync(null);
                }

                break;
            case "verificar-virus":
                Navigate("protecao");
                if (Home.Protection.ScanQuickCommand.CanExecute(null))
                {
                    await Home.Protection.ScanQuickCommand.ExecuteAsync(null);
                }

                break;
            case "testar-conexao":
                Navigate("conexao");
                if (Connection.TestCommand.CanExecute(null))
                {
                    Connection.Tab = ConnectionTab.Now;
                    await Connection.TestCommand.ExecuteAsync(null);
                }

                break;
            case "reparar-internet":
                Navigate("conexao");
                if (Connection.AskRepairCommand.CanExecute(null))
                {
                    Connection.AskRepairCommand.Execute(null);
                }

                break;
            case "conferir-pecas":
                Navigate("saude");
                Hardware.Tab = HardwareTab.Health;
                if (Hardware.CheckCommand.CanExecute(null))
                {
                    await Hardware.CheckCommand.ExecuteAsync(null);
                }

                break;
            case "configuracao-pc":
                Hardware.Tab = HardwareTab.Specs;
                Navigate("saude");
                break;
            case "ficha-tecnica":
                Navigate("saude");
                await Hardware.OpenSheetCommand.ExecuteAsync(null);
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
        "por-que-lento" => "\uE9D9",
        "verificar-virus" => "\uEA18",
        "arquivos-pesados" => "\uEDA2",
        "testar-conexao" => "\uE701",
        "reparar-internet" => "\uE90F",
        "conferir-pecas" => "\uE95E",
        "configuracao-pc" => "\uE950",
        "ficha-tecnica" => "\uE8A5",
        "tema" => "\uE793",
        "tour" => "\uE897",
        "chat" => "\uE8BD",
        _ => Items.Concat(ToolPages).FirstOrDefault(i => "ir:" + i.Key == id)?.Glyph ?? "\uE8A7",
    };

    private List<QuickCommand> BuildCommands()
    {
        List<QuickCommand> list =
        [
            new("limpeza-rapida", "Limpeza rápida", "Ações", "limpar lixo temporarios rapido", "Ctrl+L"),
            new("liberar-memoria", "Liberar memória agora", "Ações", "ram otimizar memoria", "Ctrl+M"),
            new("analisar-lixo", "Analisar lixo", "Ações", "temporarios cache navegador lixeira"),
            new("por-que-lento", "Por que meu PC está lento?", "Ações", "lento devagar travando trava lag demora desempenho diagnostico"),
            new("verificar-virus", "Verificar vírus (rápida)", "Ações", "virus antivirus malware defender protecao ameaca"),
            new("arquivos-pesados", "Analisar arquivos pesados", "Ações", "disco espaco grandes mapa"),
            new("testar-conexao", "Testar a conexão", "Ações", "internet wifi wi-fi ping lento caindo rede velocidade"),
            new("reparar-internet", "Reparar a internet", "Ações", "sem internet caiu wifi conexao rede consertar"),
            new("conferir-pecas", "Conferir a saúde das peças", "Ações", "saude pc disco ssd hd temperatura vida defeito smart bateria"),
            new("configuracao-pc", "Ver a configuração do PC", "Ações", "pecas hardware processador placa de video memoria placa mae componentes"),
            new("ficha-tecnica", "Baixar a ficha técnica do PC", "Ações", "pdf especificacoes configuracao vender suporte pecas"),
            new("tema", "Alternar tema claro e escuro", "Ações", "tema escuro claro aparencia"),
            new("tour", "Ver o tour da Clari", "Ajuda", "ajuda tutorial boas vindas como usar clari"),
            new("chat", "Conversar com a Clari", "Ajuda", "chat conversa assistente ajuda clari perguntar"),
        ];
        var pages = AllPages.ToList();
        for (var i = 0; i < pages.Count; i++)
        {
            list.Add(new QuickCommand("ir:" + pages[i].Key, $"Ir para {pages[i].Title}", "Páginas", pages[i].Key, i < 9 ? $"Ctrl+{i + 1}" : string.Empty));
        }

        list.Add(new QuickCommand("ir:ferramentas", "Ver todas as ferramentas", "Páginas", "ferramentas ferramenta tools", string.Empty));
        list.Add(new QuickCommand("ir:configuracoes", "Ir para Configurações", "Páginas", "configuracoes opcoes preferencias", string.Empty));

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
