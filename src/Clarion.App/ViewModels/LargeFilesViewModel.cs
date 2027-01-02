using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.DiskUsage;
using Clarion.Core.Formatting;
using Clarion.Core.IO;

namespace Clarion.App.ViewModels;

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

    /// <summary>Mandando arquivos para a Lixeira: usa o cartão da leitura, sem os números dela.</summary>
    [ObservableProperty]
    public partial bool IsRecycling { get; set; }

    public bool IsIdle => !IsScanning && !Scanned;

    public bool HasReport => !IsScanning && Scanned;

    [ObservableProperty]
    public partial string ProgressTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProgressDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial long TotalBytes { get; set; }

    /// <summary>De 0 a 100, ou -1 quando não dá para saber o total (a barra fica indeterminada).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPercent))]
    public partial double Percent { get; set; } = -1;

    public bool HasPercent => Percent >= 0;

    [ObservableProperty]
    public partial string EtaText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReadText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FilesReadText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ElapsedText { get; set; } = string.Empty;

    /// <summary>Frase do mascote, que muda de tempos em tempos durante a leitura.</summary>
    [ObservableProperty]
    public partial string TipText { get; set; } = string.Empty;

    private static readonly string[] s_tips =
    [
        "Procurando os arquivos que mais ocupam espaço...",
        "Só estou lendo. Nada é apagado sem você marcar e confirmar.",
        "Pastas de download e vídeos costumam guardar os maiores.",
        "Instaladores antigos e arquivos .zip esquecidos aparecem bastante.",
        "Quase sempre poucos arquivos ocupam a maior parte do disco.",
        "Pode continuar usando o PC enquanto eu procuro.",
    ];

    // Tamanho lido em leituras anteriores, para estimar pastas cujo total não se conhece
    private static readonly Dictionary<string, long> s_lastSizes = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>Explica quando a lista mostra menos do que o total do tipo (ou nada).</summary>
    [ObservableProperty]
    public partial string? FilesNotice { get; set; }

    private IReadOnlyList<KindUsage> _kinds = [];
    private long _fileCount;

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
        StatusText = null;
        ProgressTitle = $"Lendo {location.Label}";
        ProgressDetail = "Preparando...";
        var expected = location.ExpectedBytes ?? (s_lastSizes.TryGetValue(location.Path, out var last) ? last : null);
        var estimator = new ScanEstimator(expected);
        var clock = Stopwatch.StartNew();
        DiskScanProgress latest = new(0, 0, 0, string.Empty);
        var tip = 0;
        TipText = s_tips[0];
        Percent = expected is null ? -1 : 0;
        EtaText = expected is null ? "Calculando o tempo..." : "Estimando o tempo...";
        UpdateScanTexts(latest, clock.Elapsed);
        IsScanning = true;

        var progress = new Progress<DiskScanProgress>(p =>
        {
            latest = p;
            ProgressDetail = p.CurrentFolder;
        });

        // Um relógio de 1 s atualiza porcentagem, tempo e frases mesmo quando uma pasta demora.
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            var elapsed = clock.Elapsed;
            UpdateScanTexts(latest, elapsed);
            var estimate = estimator.Update(latest.Bytes, elapsed);
            if (estimate.Fraction is double fraction)
            {
                Percent = Math.Max(Percent, Math.Floor(fraction * 100)); // nunca volta
            }

            if (estimate.Remaining is TimeSpan remaining)
            {
                EtaText = Duration.Remaining(remaining);
            }

            if ((int)elapsed.TotalSeconds % 5 == 0)
            {
                tip = (tip + 1) % s_tips.Length;
                TipText = s_tips[tip];
            }
        };
        timer.Start();

        try
        {
            var token = _cancellation.Token;
            var report = await Task.Run(() => _scanner.Scan(location.Path, 600, progress, cancellationToken: token), token);
            s_lastSizes[location.Path] = report.Root.Size;
            Percent = 100;
            EtaText = "Pronto!";
            Load(report);
            Scanned = true;
        }
        catch (OperationCanceledException)
        {
            // Cancelado: volta para o estado anterior.
        }
        finally
        {
            timer.Stop();
            IsScanning = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    private bool CanScan() => !IsScanning && SelectedLocation is not null;

    private void UpdateScanTexts(DiskScanProgress progress, TimeSpan elapsed)
    {
        ReadText = ByteSize.Format(progress.Bytes);
        FilesReadText = progress.Files.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        ElapsedText = Duration.Elapsed(elapsed);
    }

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
        if (item is not null)
        {
            FileActions.ShowInFolder(item.File.Path);
        }
    }

    [RelayCommand]
    private static void OpenFile(LargeFileItem? item)
    {
        if (item is not null)
        {
            FileActions.Open(item.File.Path, item.File.Kind);
        }
    }

    [RelayCommand]
    private static void ShowProperties(LargeFileItem? item)
    {
        if (item is not null)
        {
            FileActions.ShowProperties(item.File.Path);
        }
    }

    [RelayCommand]
    private static void CopyPath(LargeFileItem? item)
    {
        if (item is not null)
        {
            FileActions.CopyPath(item.File.Path);
        }
    }

    [RelayCommand]
    private static void ToggleMark(LargeFileItem? item)
    {
        if (item is { CanRemove: true })
        {
            item.IsChecked = !item.IsChecked;
        }
    }

    /// <summary>O arquivo aberto em "Ver origem e detalhes", ou nulo.</summary>
    [ObservableProperty]
    public partial FileDetails? Details { get; set; }

    [RelayCommand]
    private void ShowDetails(LargeFileItem? item)
    {
        if (item is null)
        {
            return;
        }

        var culture = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        string created;
        try
        {
            created = File.GetCreationTime(item.File.Path).ToString("d 'de' MMMM 'de' yyyy, HH:mm", culture);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            created = "não disponível";
        }

        var download = FileActions.ReadDownloadOrigin(item.File.Path);
        Details = new FileDetails(
            item,
            FileOrigin.Describe(item.File.Path),
            created,
            item.File.LastWriteTimeUtc.ToLocalTime().ToString("d 'de' MMMM 'de' yyyy, HH:mm", culture),
            download?.HostUrl,
            download?.ReferrerUrl,
            download is null ? null : download.ZoneName);
    }

    [RelayCommand]
    private void CloseDetails() => Details = null;

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RecycleSelectedAsync()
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

        var outcome = await SendAsync([.. chosen.Select(f => f.File.Path)]);
        var moved = 0;
        long movedBytes = 0;
        var failed = new List<string>();
        foreach (var (item, went) in chosen.Zip(outcome))
        {
            if (went)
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

        StatusText = null;
        StatusIsError = failed.Count > 0;
        StatusText = failed.Count == 0 && outcome.Count == chosen.Count
            ? $"{moved} {(moved == 1 ? "arquivo foi" : "arquivos foram")} para a Lixeira ({ByteSize.Format(movedBytes)}). Esvazie a Lixeira na Limpeza para liberar o espaço."
            : outcome.Count < chosen.Count ? $"Você parou no meio: {moved} foram para a Lixeira ({ByteSize.Format(movedBytes)}) e o resto continua no lugar."
            : $"{moved} foram para a Lixeira. {failed.Count} não puderam sair (em uso ou sem permissão): {string.Join(", ", failed.Take(3))}{(failed.Count > 3 ? "..." : string.Empty)}";

        if (CurrentFolder is { } current)
        {
            ShowFolder(current);
        }

        TotalBytes = _root?.Size ?? 0;
    }

    /// <summary>
    /// Manda um por um, fora da tela: um arquivo de vários gigas pode demorar e a janela não pode congelar.
    /// Usa o mesmo cartão da leitura, com o botão de cancelar. Devolve se cada um saiu, até onde chegou.
    /// </summary>
    private async Task<List<bool>> SendAsync(List<string> paths)
    {
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        StatusText = null;
        ProgressTitle = "Mandando para a Lixeira";
        ProgressDetail = PathGuard.FileName(paths[0]);
        TipText = "Dá para restaurar pela Lixeira até você esvaziá-la.";
        Percent = 0;
        EtaText = $"0 de {paths.Count:N0}";
        IsRecycling = true;
        IsScanning = true;
        var progress = new Progress<int>(done =>
        {
            Percent = Math.Floor(100.0 * done / paths.Count);
            EtaText = $"{done:N0} de {paths.Count:N0}";
            ProgressDetail = done < paths.Count ? PathGuard.FileName(paths[done]) : string.Empty;
        });

        try
        {
            return await OffScreen.RunAsync("Clarion: Lixeira", ApartmentState.STA, () =>
            {
                var outcome = new List<bool>(paths.Count);
                foreach (var path in paths)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    // Confere de novo na hora: o arquivo pode ter mudado de lugar desde a análise.
                    outcome.Add(_guard.CanRemove(path) && _recycler.SendToRecycleBin(path));
                    ((IProgress<int>)progress).Report(outcome.Count);
                }

                return outcome;
            });
        }
        finally
        {
            IsScanning = false;
            IsRecycling = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    private bool HasSelection() => SelectedBytes > 0;

    private void Load(DiskUsageReport report)
    {
        _root = report.Root;
        _files.Clear();
        _files.AddRange(report.LargestFiles);
        _kinds = report.Kinds;
        _fileCount = report.FileCount;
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

        var atRoot = folder is null || folder.Parent is null;
        var where = atRoot ? "no total" : $"em {folder!.Name}";
        FilesTitle = matches.Count == 0 ? "Nenhum arquivo grande aqui" : $"Maiores arquivos {where}";
        FilesNotice = BuildNotice(kind, atRoot, matches);
        UpdateSelection();
    }

    /// <summary>
    /// A lista guarda só os maiores arquivos de cada tipo (para não virar uma lista de centenas de
    /// milhares de linhas). Quando um tipo tem muito mais arquivos do que aparecem, ou nenhum dentro
    /// da pasta aberta, esta frase explica o porquê.
    /// </summary>
    private string? BuildNotice(FileKind? kind, bool atRoot, List<LargeFile> shown)
    {
        var shownBytes = ByteSize.Format(shown.Sum(f => f.Size));
        if (!atRoot)
        {
            return shown.Count == 0
                ? "Nenhum dos maiores arquivos da leitura está nesta pasta. Ela é feita de arquivos menores; o tamanho dela aparece no mapa acima."
                : "Nesta pasta aparecem só os arquivos que estão entre os maiores da leitura. Os menores entram no tamanho da pasta, mas não na lista.";
        }

        if (kind is null)
        {
            return shown.Count < _fileCount
                ? $"Mostrando os {shown.Count} maiores de {_fileCount:N0} arquivos lidos ({shownBytes}). O resto são arquivos menores."
                : null;
        }

        var usage = _kinds.FirstOrDefault(k => k.Kind == kind);
        if (usage is null)
        {
            return null;
        }

        var name = FileKinds.DisplayName(kind.Value).ToLower(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        if (shown.Count == 0)
        {
            return $"Os {usage.Count:N0} arquivos de {name} somam {ByteSize.Format(usage.Size)}, mas nenhum está entre os maiores. São muitos arquivos pequenos.";
        }

        if (shown.Count >= usage.Count)
        {
            return null;
        }

        var average = ByteSize.Format(usage.Size / Math.Max(1, usage.Count));
        return $"Mostrando os {shown.Count} maiores de {usage.Count:N0} arquivos de {name}: {shownBytes} de {ByteSize.Format(usage.Size)}. "
            + $"Os outros são pequenos (em média {average} cada) e por isso ficam fora da lista.";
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
