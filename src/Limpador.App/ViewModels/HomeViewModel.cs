using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Limpador.Core.Cleaning;
using Limpador.Core.Formatting;
using Limpador.Core.Health;

namespace Limpador.App.ViewModels;

/// <summary>Tela inicial: o índice de saúde, a memória ao vivo e o que dá para liberar.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private const string RecycleBinId = "windows.recycle-bin";
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly StatTile _systemTile = new("Arquivos temporários", TileTone.Accent);
    private readonly StatTile _browserTile = new("Cache de navegadores", TileTone.Accent2);
    private readonly StatTile _recycleTile = new("Lixeira", TileTone.Neutral);
    private readonly StatTile _diskTile = new("Disco", TileTone.Accent);
    private DriveSnapshot _drive;

    public HomeViewModel(CleanupViewModel cleanup, MemoryViewModel memory)
    {
        Cleanup = cleanup;
        Memory = memory;
        Tiles = [_systemTile, _browserTile, _recycleTile, _diskTile];
        Cleanup.PropertyChanged += OnCleanupChanged;
        Memory.PropertyChanged += OnMemoryChanged;
        RefreshDrive();
        RefreshTiles();
        RefreshHealth();
    }

    public event EventHandler<string>? NavigateRequested;

    public CleanupViewModel Cleanup { get; }

    public MemoryViewModel Memory { get; }

    public ObservableCollection<StatTile> Tiles { get; }

    public string DateText => s_culture.TextInfo.ToTitleCase(DateTime.Now.ToString("dddd, d 'de' MMMM", s_culture)).Replace(" De ", " de ", StringComparison.Ordinal);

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

    [ObservableProperty]
    public partial string HealthTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HealthMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FooterText { get; set; } = string.Empty;

    public bool IsProtectionOn => Memory.AutoCleanEnabled;

    public string ProtectionText => Memory.AutoCleanEnabled
        ? $"Proteção de memória ligada · {Memory.ThresholdPercent:0}%"
        : "Proteção de memória desligada";

    /// <summary>Chamado quando a tela aparece. Na primeira vez já faz a análise (que só lê arquivos).</summary>
    public void OnShown()
    {
        RefreshDrive();
        RefreshTiles();
        RefreshHealth();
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

    [RelayCommand]
    private void Navigate(string key) => NavigateRequested?.Invoke(this, key);

    private void OnCleanupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CleanupViewModel.State) or nameof(CleanupViewModel.FoundBytes))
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
                OnPropertyChanged(nameof(IsProtectionOn));
                OnPropertyChanged(nameof(ProtectionText));
                break;
        }
    }

    private void RefreshHealth()
    {
        long? reclaimable = Cleanup.HasResults ? Cleanup.FoundBytes : null;
        var report = HealthScore.Evaluate(new HealthInput(_drive.UsedFraction, Memory.UsedPercent, reclaimable));
        HealthScoreValue = report.Score;
        HealthLevel = report.Level;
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

    private void RefreshTiles()
    {
        var categories = Cleanup.HasResults ? Cleanup.Categories.Where(c => c.IsAvailable).ToList() : [];
        var total = Math.Max(1, categories.Sum(c => c.Bytes));

        var system = categories.Where(c => c.Category.Group != CategoryGroup.Navegadores && c.Id != RecycleBinId).Sum(c => c.Bytes);
        var browsers = categories.Where(c => c.Category.Group == CategoryGroup.Navegadores).Sum(c => c.Bytes);
        var recycle = categories.Where(c => c.Id == RecycleBinId).Sum(c => c.Bytes);

        Fill(_systemTile, system, "cache do Windows e relatórios de erro");
        Fill(_browserTile, browsers, "Chrome, Edge, Brave e Firefox");
        Fill(_recycleTile, recycle, "itens apagados que ainda ocupam espaço");

        _diskTile.Value = $"{ByteSize.Format(_drive.FreeBytes)} livres";
        _diskTile.Caption = $"de {ByteSize.Format(_drive.TotalBytes)} no disco {_drive.Name}";
        _diskTile.Fraction = _drive.UsedFraction;
        _diskTile.Tone = _drive.UsedFraction >= 0.9 ? TileTone.Warning : TileTone.Accent;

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
