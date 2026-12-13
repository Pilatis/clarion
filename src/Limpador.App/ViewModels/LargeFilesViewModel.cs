using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Limpador.App.Services;
using Limpador.Core.DiskUsage;
using Limpador.Core.Formatting;
using Limpador.Core.IO;

namespace Limpador.App.ViewModels;

/// <summary>
/// Arquivos pesados: varre uma unidade, mostra um mapa das pastas e os maiores arquivos.
/// Arquivos só saem depois de marcados e confirmados, e vão para a Lixeira (dá para restaurar).
/// </summary>
public sealed partial class LargeFilesViewModel : ObservableObject
{
    private const int MaxBlocks = 22;
    private const int MaxListed = 150;

    private readonly DiskUsageScanner _scanner;
    private readonly RemovalGuard _guard;
    private readonly FileRecycler _recycler;
    private readonly DialogService _dialogs;
    private readonly List<LargeFile> _files = [];
    private CancellationTokenSource? _cancellation;
    private FolderUsage? _root;

    public LargeFilesViewModel(DiskUsageScanner scanner, RemovalGuard guard, FileRecycler recycler, DialogService dialogs)
    {
        _scanner = scanner;
        _guard = guard;
        _recycler = recycler;
        _dialogs = dialogs;
        Locations = BuildLocations();
        SelectedLocation = Locations.Count > 0 ? Locations[0] : null;
    }

    public IReadOnlyList<ScanLocation> Locations { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    public partial ScanLocation? SelectedLocation { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(HasReport))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(HasReport))]
    public partial bool Scanned { get; set; }

    public bool IsIdle => !IsScanning && !Scanned;

    public bool HasReport => !IsScanning && Scanned;

    [ObservableProperty]
    public partial string ProgressTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProgressDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial long TotalBytes { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoUp))]
    [NotifyCanExecuteChangedFor(nameof(GoUpCommand))]
    public partial FolderUsage? CurrentFolder { get; set; }

    public bool CanGoUp => CurrentFolder?.Parent is not null;

    public ObservableCollection<Breadcrumb> Breadcrumbs { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TreemapBlock> Blocks { get; set; } = [];

    [ObservableProperty]
    public partial string FolderSizeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<GroupSummary> KindSlices { get; set; } = [];

    public ObservableCollection<KindChoice> KindChoices { get; } = [];

    public ObservableCollection<LargeFileItem> Files { get; } = [];

    [ObservableProperty]
    public partial string FilesTitle { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecycleSelectedCommand))]
    public partial long SelectedBytes { get; set; }

    [ObservableProperty]
    public partial int SelectedCount { get; set; }

    public string SelectedText => SelectedCount == 0
        ? "Marque os arquivos que quer tirar do disco"
        : $"{SelectedCount} {(SelectedCount == 1 ? "arquivo marcado" : "arquivos marcados")}  ·  {ByteSize.Format(SelectedBytes)}";

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    private FileKind? KindFilter => KindChoices.FirstOrDefault(k => k.IsSelected)?.Kind;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanAsync()
    {
        if (SelectedLocation is not { } location)
        {
            return;
        }

        _cancellation = new CancellationTokenSource();
        IsScanning = true;
        StatusText = null;
        ProgressTitle = $"Lendo {location.Label}...";
        ProgressDetail = "Isso pode levar alguns minutos em um disco cheio.";
        var progress = new Progress<DiskScanProgress>(p =>
        {
            ProgressTitle = $"{ByteSize.Format(p.Bytes)} lidos em {p.Files:N0} arquivos";
            ProgressDetail = p.CurrentFolder;
        });

        try
        {
            var token = _cancellation.Token;
            var report = await Task.Run(() => _scanner.Scan(location.Path, 600, progress, token), token);
            Load(report);
            Scanned = true;
        }
        catch (OperationCanceledException)
        {
            // Cancelado: volta para o estado anterior.
        }
        finally
        {
            IsScanning = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    private bool CanScan() => !IsScanning && SelectedLocation is not null;

    [RelayCommand]
    private void Cancel() => _cancellation?.Cancel();

    [RelayCommand]
    private void OpenBlock(TreemapBlock? block)
    {
        if (block?.Folder is { } folder)
        {
            ShowFolder(folder);
        }
    }

    [RelayCommand]
    private void OpenCrumb(Breadcrumb? crumb)
    {
        if (crumb is not null)
        {
            ShowFolder(crumb.Folder);
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void GoUp()
    {
        if (CurrentFolder?.Parent is { } parent)
        {
            ShowFolder(parent);
        }
    }

    [RelayCommand]
    private void SelectKind(KindChoice? choice)
    {
        foreach (var k in KindChoices)
        {
            k.IsSelected = ReferenceEquals(k, choice);
        }

        RefreshFiles();
    }

    [RelayCommand]
    private static void OpenLocation(LargeFileItem? item)
    {
        if (item is null)
        {
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.File.Path}\"") { UseShellExecute = true })?.Dispose();
    }

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void RecycleSelected()
    {
        var chosen = Files.Where(f => f.IsChecked && f.CanRemove).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        var total = chosen.Sum(f => f.File.Size);
        var request = new ConfirmRequest(
            Title: $"Mandar {ByteSize.Format(total)} para a Lixeira?",
            Message: "Estes arquivos vão para a Lixeira do Windows. Dá para restaurar por lá até você esvaziá-la, e o espaço só volta depois de esvaziar.",
            Details: [.. chosen.Select(f => $"{f.Name}  ·  {f.SizeText}")],
            Warnings: [],
            ConfirmText: "Mandar para a Lixeira");
        if (!_dialogs.Confirm(request))
        {
            return;
        }

        var moved = 0;
        long movedBytes = 0;
        var failed = new List<string>();
        foreach (var item in chosen)
        {
            // Confere de novo na hora: o arquivo pode ter mudado de lugar desde a análise.
            if (_guard.CanRemove(item.File.Path) && _recycler.SendToRecycleBin(item.File.Path))
            {
                moved++;
                movedBytes += item.File.Size;
                _files.Remove(item.File);
                FindFolder(item.File.Folder)?.Subtract(item.File.Size, ownFile: true);
            }
            else
            {
                failed.Add(item.Name);
            }
        }

        StatusText = failed.Count == 0
            ? $"{moved} {(moved == 1 ? "arquivo foi" : "arquivos foram")} para a Lixeira ({ByteSize.Format(movedBytes)}). Esvazie a Lixeira na Limpeza para liberar o espaço."
            : $"{moved} foram para a Lixeira. {failed.Count} não puderam sair (em uso ou sem permissão): {string.Join(", ", failed.Take(3))}{(failed.Count > 3 ? "..." : string.Empty)}";

        if (CurrentFolder is { } current)
        {
            ShowFolder(current);
        }

        TotalBytes = _root?.Size ?? 0;
    }

    private bool HasSelection() => SelectedBytes > 0;

    private void Load(DiskUsageReport report)
    {
        _root = report.Root;
        _files.Clear();
        _files.AddRange(report.LargestFiles);
        TotalBytes = report.Root.Size;
        SummaryText = $"{report.FileCount:N0} arquivos em {report.FolderCount:N0} pastas  ·  lido em {report.Elapsed.TotalSeconds:0} s";

        var kinds = report.Kinds.Take(6).ToList();
        var others = report.Kinds.Skip(6).Sum(k => k.Size);
        var total = Math.Max(1, report.Kinds.Sum(k => k.Size));
        var slices = kinds.Select((k, i) => new GroupSummary(FileKinds.DisplayName(k.Kind), ByteSize.Format(k.Size), (double)k.Size / total, i)).ToList();
        if (others > 0)
        {
            slices.Add(new GroupSummary("Outros", ByteSize.Format(others), (double)others / total, 5));
        }

        KindSlices = slices;
        KindChoices.Clear();
        KindChoices.Add(new KindChoice(null, "Todos", 0, -1) { IsSelected = true });
        foreach (var (k, i) in report.Kinds.Select((k, i) => (k, i)).Where(x => x.k.Size > 0))
        {
            KindChoices.Add(new KindChoice(k.Kind, FileKinds.DisplayName(k.Kind), k.Size, Math.Min(i, 5)));
        }

        ShowFolder(report.Root);
    }

    private void ShowFolder(FolderUsage folder)
    {
        CurrentFolder = folder;

        Breadcrumbs.Clear();
        for (var node = folder; node is not null; node = node.Parent)
        {
            Breadcrumbs.Insert(0, new Breadcrumb(node.Name, node));
        }

        var shown = folder.Children.Take(MaxBlocks).ToList();
        var blocks = shown.Select((c, i) => new TreemapBlock(c.Name, c.Size, i, c)).ToList();
        var rest = folder.Size - folder.OwnFilesSize - shown.Sum(c => c.Size);
        if (folder.OwnFilesSize > 0)
        {
            blocks.Add(new TreemapBlock("Arquivos nesta pasta", folder.OwnFilesSize, 5, null));
        }

        if (rest > 0)
        {
            blocks.Add(new TreemapBlock("Pastas menores", rest, 5, null));
        }

        Blocks = [.. blocks.OrderByDescending(b => b.Size)];
        FolderSizeText = ByteSize.Format(folder.Size);
        RefreshFiles();
    }

    private void RefreshFiles()
    {
        foreach (var item in Files)
        {
            item.PropertyChanged -= OnItemChanged;
        }

        Files.Clear();
        var folder = CurrentFolder;
        var kind = KindFilter;
        var matches = _files
            .Where(f => folder is null || folder.Parent is null || PathGuard.IsWithin(folder.Path, f.Path))
            .Where(f => kind is null || f.Kind == kind)
            .Take(MaxListed)
            .ToList();

        var max = Math.Max(1, matches.FirstOrDefault()?.Size ?? 1);
        foreach (var file in matches)
        {
            var item = new LargeFileItem(file, _guard.WhyBlocked(file.Path), (double)file.Size / max);
            item.PropertyChanged += OnItemChanged;
            Files.Add(item);
        }

        var where = folder is null || folder.Parent is null ? "no total" : $"em {folder.Name}";
        FilesTitle = matches.Count == 0 ? "Nenhum arquivo grande aqui" : $"Maiores arquivos {where}";
        UpdateSelection();
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LargeFileItem.IsChecked))
        {
            UpdateSelection();
        }
    }

    private void UpdateSelection()
    {
        var chosen = Files.Where(f => f.IsChecked && f.CanRemove).ToList();
        SelectedCount = chosen.Count;
        SelectedBytes = chosen.Sum(f => f.File.Size);
        OnPropertyChanged(nameof(SelectedText));
    }

    private FolderUsage? FindFolder(string path)
    {
        var node = _root;
        while (node is not null)
        {
            if (string.Equals(node.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            var next = node.Children.FirstOrDefault(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase) || PathGuard.IsWithin(c.Path, path));
            if (next is null)
            {
                return node; // pasta pequena que saiu da árvore: desconta da mais próxima
            }

            node = next;
        }

        return null;
    }

    private static List<ScanLocation> BuildLocations()
    {
        var list = new List<ScanLocation>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
                {
                    continue;
                }

                var name = drive.Name.TrimEnd('\\');
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? $"Disco {name}" : $"{drive.VolumeLabel} ({name})";
                list.Add(new ScanLocation(label, drive.RootDirectory.FullName,
                    $"{ByteSize.Format(drive.AvailableFreeSpace)} livres de {ByteSize.Format(drive.TotalSize)}", ""));
            }
            catch (IOException)
            {
                // Unidade sumiu no meio da leitura.
            }
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            list.Add(new ScanLocation("Minha pasta", profile, "Documentos, Downloads, Vídeos...", ""));
        }

        return list;
    }
}
