using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Cleaning;
using Clarion.Core.Formatting;
using Clarion.Core.Hardware;
using Clarion.Core.Health;

namespace Clarion.App.ViewModels;

/// <summary>Tela inicial: o índice de saúde, a memória ao vivo e o que dá para liberar.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private const string RecycleBinId = "windows.recycle-bin";
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly StatTile _systemTile = new("Arquivos temporários", TileTone.Accent);
    private readonly StatTile _browserTile = new("Cache de navegadores", TileTone.Accent2);
    private readonly StatTile _recycleTile = new("Lixeira", TileTone.Neutral);
    private readonly StatTile _diskTile = new("Disco", TileTone.Accent);
    private readonly StatTile _cpuTile = new("Processador", TileTone.Accent, TileVisual.Line);
    private readonly StatTile _reclaimTile = new("Para liberar", TileTone.Accent2, TileVisual.Segments);
    private readonly UsageService _usage;
    private DriveSnapshot _drive;
    private bool _live;

    public HomeViewModel(CleanupViewModel cleanup, MemoryViewModel memory, ProtectionViewModel protection, HardwareViewModel hardware, SlownessViewModel slowness, UsageService usage)
    {
        Cleanup = cleanup;
        Memory = memory;
        Protection = protection;
        Hardware = hardware;
        Slowness = slowness;
        _usage = usage;
        Tiles = [_cpuTile, _reclaimTile, _diskTile, _systemTile, _browserTile, _recycleTile];
        _cpuTile.Caption = $"{Environment.ProcessorCount} núcleos";
        Cleanup.PropertyChanged += OnCleanupChanged;
        Memory.PropertyChanged += OnMemoryChanged;
        Protection.NavigateRequested += (_, key) => NavigateRequested?.Invoke(this, key);
        Protection.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProtectionViewModel.State))
            {
                RefreshHealth();
            }
        };
        Hardware.StateChanged += (_, _) => RefreshHealth();
        RefreshDrive();
        RefreshTiles();
        RefreshHealth();
    }

    public event EventHandler<string>? NavigateRequested;

    public CleanupViewModel Cleanup { get; }

    public MemoryViewModel Memory { get; }

    public ProtectionViewModel Protection { get; }

    public HardwareViewModel Hardware { get; }

    /// <summary>Um disco pode parar: nada no Início é mais urgente do que abrir a página dele.</summary>
    [ObservableProperty]
    public partial bool DiskIsFailing { get; set; }

    /// <summary>"Por que meu PC está lento?": o cartão daqui abre a página dele.</summary>
    public SlownessViewModel Slowness { get; }

    public ObservableCollection<StatTile> Tiles { get; }

    public string DateText
    {
        get
        {
            var text = DateTime.Now.ToString("dddd, d 'de' MMMM", s_culture);
            return char.ToUpper(text[0], s_culture) + text[1..];
        }
    }

    public string Greeting
    {
        get
        {
            var period = DateTime.Now.Hour switch
            {
                < 5 => "Boa noite",
                < 12 => "Bom dia",
                < 18 => "Boa tarde",
                _ => "Boa noite",
            };
            var name = FriendlyUserName();
            return name is null ? period : $"{period}, {name}";
        }
    }

    [ObservableProperty]
    public partial int HealthScoreValue { get; set; }

    [ObservableProperty]
    public partial HealthLevel HealthLevel { get; set; }

    /// <summary>Como a Clari aparece no início: procurando, feliz, preocupada ou dormindo de madrugada.</summary>
    [ObservableProperty]
    public partial Controls.MascotMood ClariMood { get; set; } = Controls.MascotMood.Happy;

    [ObservableProperty]
    public partial string HealthTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HealthMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FooterText { get; set; } = string.Empty;

    public bool IsAutoCleanOn => Memory.AutoCleanEnabled;

    public string AutoCleanText => Memory.AutoCleanEnabled
        ? $"Limpeza de memória automática · {Memory.ThresholdPercent:0}%"
        : "Limpeza de memória automática desligada";

    /// <summary>Chamado quando a tela aparece. Na primeira vez já faz a análise (que só lê arquivos).</summary>
    public void OnShown()
    {
        RefreshDrive();
        RefreshTiles();
        RefreshHealth();
        _ = Protection.RefreshAsync();
        if (Cleanup.IsNotAnalyzed && AnalyzeCommand.CanExecute(null))
        {
            AnalyzeCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task AnalyzeAsync()
    {
        if (Cleanup.AnalyzeCommand.CanExecute(null))
        {
            await Cleanup.AnalyzeCommand.ExecuteAsync(null);
        }

        RefreshDrive();
        RefreshTiles();
        RefreshHealth();
    }

    /// <summary>Começa a ler o processador enquanto a tela inicial está aberta.</summary>
    public void StartLive()
    {
        if (_live)
        {
            return;
        }

        _live = true;
        _usage.Updated += OnUsageUpdated;
        _usage.Start();
    }

    public void StopLive()
    {
        if (!_live)
        {
            return;
        }

        _live = false;
        _usage.Updated -= OnUsageUpdated;
        _usage.Stop();
    }

    private void OnUsageUpdated(object? sender, UsageSnapshot snapshot)
    {
        _cpuTile.Value = Clarion.Core.Formatting.Percent.Format(snapshot.CpuPercent);
        _cpuTile.Caption = $"{Environment.ProcessorCount} núcleos · {snapshot.ProcessCount} processos";
        _cpuTile.Tone = snapshot.CpuPercent >= 85 ? TileTone.Warning : TileTone.Accent;
        _cpuTile.History.Add(snapshot.CpuPercent);
        while (_cpuTile.History.Count > _cpuTile.HistoryCapacity)
        {
            _cpuTile.History.RemoveAt(0);
        }
    }

    [RelayCommand]
    private void Navigate(string key) => NavigateRequested?.Invoke(this, key);

    private void OnCleanupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CleanupViewModel.State) or nameof(CleanupViewModel.FoundBytes) or nameof(CleanupViewModel.Groups))
        {
            RefreshTiles();
            RefreshHealth();
        }
    }

    private void OnMemoryChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MemoryViewModel.UsedPercent):
                RefreshHealth();
                break;
            case nameof(MemoryViewModel.AutoCleanEnabled) or nameof(MemoryViewModel.ThresholdPercent):
                OnPropertyChanged(nameof(IsAutoCleanOn));
                OnPropertyChanged(nameof(AutoCleanText));
                break;
        }
    }

    private void RefreshHealth()
    {
        long? reclaimable = Cleanup.HasResults ? Cleanup.FoundBytes : null;
        var report = HealthScore.Evaluate(new HealthInput(_drive.UsedFraction, Memory.UsedPercent, reclaimable, Protection.State, Hardware.DiskState));
        DiskIsFailing = report.MainIssue == HealthIssue.DiskFailing;
        HealthScoreValue = report.Score;
        HealthLevel = report.Level;
        ClariMood = Cleanup.IsBusy ? Controls.MascotMood.Searching
            : report.Level == HealthLevel.Poor ? Controls.MascotMood.Worried
            : report.Level == HealthLevel.Good && DateTime.Now.Hour is >= 1 and < 6 ? Controls.MascotMood.Sleeping
            : Controls.MascotMood.Happy;
        HealthTitle = report.Level switch
        {
            HealthLevel.Good => "Seu PC está em boa forma",
            HealthLevel.Fair => "Alguns pontos merecem atenção",
            _ => "Seu PC precisa de atenção",
        };

        var found = ByteSize.Format(Cleanup.FoundBytes);
        var canFree = Cleanup.HasResults && Cleanup.FoundBytes > 0;
        HealthMessage = report.MainIssue switch
        {
            HealthIssue.DiskFailing => $"{WorstDiskPlace} está avisando que pode parar. Copie seus arquivos antes de tudo.",
            HealthIssue.DiskWorn when Hardware.WorstDisk is { } worst => $"{HardwareText.Place(worst.Disk)}: {HardwareText.Explain(worst)}",
            HealthIssue.ThreatFound => "O Defender encontrou uma ameaça que ainda não foi resolvida. Veja no cartão Proteção, logo abaixo.",
            HealthIssue.AntivirusOff => "O antivírus está desligado, então nada olha o que você abre. Veja no cartão Proteção, logo abaixo.",
            HealthIssue.AntivirusOutdated => "A lista de vírus do Defender está antiga. Atualizar leva pouco tempo.",
            HealthIssue.DiskAlmostFull when canFree =>
                $"O disco {_drive.Name} está com só {ByteSize.Format(_drive.FreeBytes)} livres. Dá para liberar {found} sem risco agora, e você revisa a lista antes.",
            HealthIssue.DiskAlmostFull =>
                $"O disco {_drive.Name} está com só {ByteSize.Format(_drive.FreeBytes)} livres. A análise mostra o que pode sair sem risco.",
            HealthIssue.MemoryHigh =>
                $"A memória está em {Memory.PercentText}. Liberar agora devolve espaço sem fechar nenhum programa.",
            HealthIssue.JunkFound =>
                $"Encontramos {found} de arquivos temporários e cache que podem sair sem risco. Você revisa a lista antes de apagar.",
            _ when Cleanup.IsBusy => "Olhando arquivos temporários, caches e a Lixeira. A análise só lê, não apaga nada.",
            _ when canFree => $"Nada urgente. Há {found} que podem ser liberados quando você quiser.",
            _ => "Nada urgente por aqui. O monitor de memória continua de olho.",
        };

        FooterText = Cleanup.LastScan is { } scan
            ? $"Última análise às {scan.ToLocalTime():HH:mm} · {found} encontrados"
            : Cleanup.IsBusy ? "Analisando..." : "Ainda sem análise";
    }

    private string WorstDiskPlace => Hardware.WorstDisk is { } worst ? HardwareText.Place(worst.Disk) : "Um disco";

    private static string BrowserNames(IEnumerable<CategoryItemViewModel> categories)
    {
        var names = categories
            .Where(c => c.Category.Group == CategoryGroup.Navegadores)
            .Select(c => c.Category.ApplicationName)
            .OfType<string>()
            .Distinct()
            .ToList();
        return names.Count switch
        {
            0 => "dos navegadores instalados",
            1 => names[0],
            _ => $"{string.Join(", ", names.SkipLast(1))} e {names[^1]}",
        };
    }

    private void RefreshTiles()
    {
        var categories = Cleanup.HasResults ? Cleanup.Categories.Where(c => c.IsAvailable).ToList() : [];
        var total = Math.Max(1, categories.Sum(c => c.Bytes));

        var system = categories.Where(c => c.Category.Group != CategoryGroup.Navegadores && c.Id != RecycleBinId).Sum(c => c.Bytes);
        var browsers = categories.Where(c => c.Category.Group == CategoryGroup.Navegadores).Sum(c => c.Bytes);
        var recycle = categories.Where(c => c.Id == RecycleBinId).Sum(c => c.Bytes);

        Fill(_systemTile, system, "caches do Windows e de programas");
        Fill(_browserTile, browsers, BrowserNames(categories));
        Fill(_recycleTile, recycle, "itens apagados que ainda ocupam espaço");

        _diskTile.Value = $"{ByteSize.Format(_drive.FreeBytes)} livres";
        _diskTile.Caption = $"de {ByteSize.Format(_drive.TotalBytes)} no disco {_drive.Name}";
        _diskTile.Fraction = _drive.UsedFraction;
        _diskTile.Tone = _drive.UsedFraction >= 0.9 ? TileTone.Warning : TileTone.Accent;

        if (Cleanup.HasResults)
        {
            var count = categories.Count(c => c.Bytes > 0);
            _reclaimTile.Value = Cleanup.FoundText;
            _reclaimTile.Caption = $"em {count} {(count == 1 ? "categoria" : "categorias")} · revise antes";
            _reclaimTile.Segments = Cleanup.Groups;
        }
        else
        {
            _reclaimTile.Value = Cleanup.IsBusy ? "..." : "-";
            _reclaimTile.Caption = Cleanup.IsBusy ? "analisando" : "faça uma análise para ver";
            _reclaimTile.Segments = [];
        }

        void Fill(StatTile tile, long bytes, string caption)
        {
            if (!Cleanup.HasResults)
            {
                tile.Value = Cleanup.IsBusy ? "..." : "-";
                tile.Caption = Cleanup.IsBusy ? "analisando" : caption;
                tile.Fraction = 0;
                return;
            }

            tile.Value = ByteSize.Format(bytes);
            tile.Caption = caption;
            tile.Fraction = (double)bytes / total;
        }
    }

    private void RefreshDrive() => _drive = DriveSnapshot.ReadSystemDrive();

    /// <summary>Espaço livre do disco do sistema (para o chat da Clari).</summary>
    public long DiskFreeBytes => _drive.FreeBytes;

    public long DiskTotalBytes => _drive.TotalBytes;

    private static string? FriendlyUserName()
    {
        var name = Environment.UserName;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 20 || !name.All(char.IsLetter))
        {
            return null;
        }

        return char.ToUpper(name[0], s_culture) + name[1..];
    }

    private readonly record struct DriveSnapshot(string Name, long FreeBytes, long TotalBytes)
    {
        public double UsedFraction => TotalBytes <= 0 ? 0 : 1 - ((double)FreeBytes / TotalBytes);

        public static DriveSnapshot ReadSystemDrive()
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            try
            {
                var drive = new DriveInfo(root);
                return new DriveSnapshot(root.TrimEnd('\\'), drive.AvailableFreeSpace, drive.TotalSize);
            }
            catch (IOException)
            {
                return new DriveSnapshot(root.TrimEnd('\\'), 0, 0);
            }
        }
    }
}
