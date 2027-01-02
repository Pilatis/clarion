using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Cleaning;
using Clarion.Core.Formatting;
using Clarion.Core.History;

namespace Clarion.App.ViewModels;

public sealed partial class CleanupViewModel : ObservableObject
{
    private readonly CleanupCatalog _catalog;
    private readonly CleanupScanner _scanner;
    private readonly CleanupExecutor _executor;
    private readonly DialogService _dialogs;
    private readonly ElevationService _elevation;
    private readonly SettingsService _settings;
    private CancellationTokenSource? _cancellation;
    private bool _interrupted;

    private readonly CleanupHistory _history;

    public CleanupViewModel(
        CleanupCatalog catalog,
        CleanupScanner scanner,
        CleanupExecutor executor,
        DialogService dialogs,
        ElevationService elevation,
        SettingsService settings,
        CleanupHistory history,
        HistoryViewModel historyView)
    {
        _history = history;
        History = historyView;
        _catalog = catalog;
        _scanner = scanner;
        _executor = executor;
        _dialogs = dialogs;
        _elevation = elevation;
        _settings = settings;

        CategoriesView = CollectionViewSource.GetDefaultView(Categories);
        CategoriesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryItemViewModel.GroupName)));
    }

    public ObservableCollection<CategoryItemViewModel> Categories { get; } = [];

    /// <summary>O histórico de limpezas, mostrado no fim da página.</summary>
    public HistoryViewModel History { get; }

    public ICollectionView CategoriesView { get; }

    /// <summary>Quanto cada grupo (Windows, Navegadores, Programação...) representa do total encontrado.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GroupSummary> Groups { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsScanning), nameof(IsCleaning), nameof(HasResults), nameof(IsNotAnalyzed))]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(CleanCommand))]
    public partial CleanupState State { get; set; } = CleanupState.NotAnalyzed;

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial long FoundBytes { get; set; }

    [ObservableProperty]
    public partial string SelectionText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    public partial long SelectedBytes { get; set; }

    [ObservableProperty]
    public partial bool HasElevationNeeded { get; set; }

    [ObservableProperty]
    public partial string? ResultTitle { get; set; }

    /// <summary>Quanto a última limpeza liberou (a tela conta até esse número).</summary>
    [ObservableProperty]
    public partial long FreedBytes { get; set; }

    /// <summary>Sobe a cada limpeza concluída; a tela usa a mudança para disparar a comemoração.</summary>
    [ObservableProperty]
    public partial int CelebrationCount { get; set; }

    [ObservableProperty]
    public partial string? ResultDetail { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? LastScan { get; set; }

    public bool IsBusy => State is CleanupState.Scanning or CleanupState.Cleaning;

    public bool IsScanning => State == CleanupState.Scanning;

    public bool IsCleaning => State == CleanupState.Cleaning;

    /// <summary>As categorias que estão sendo limpas agora, na ordem da limpeza.</summary>
    public ObservableCollection<CategoryItemViewModel> CleaningQueue { get; } = [];

    /// <summary>Quanto ainda falta remover; a tela conta para baixo até zero.</summary>
    [ObservableProperty]
    public partial long RemainingBytes { get; set; }

    /// <summary>Sobe a cada categoria removida; a animação solta uma onda a cada valor novo.</summary>
    [ObservableProperty]
    public partial int CleaningPulse { get; set; }

    /// <summary>Verdadeiro enquanto o lixo está sendo removido; falso dispara a cena final do pop-up.</summary>
    [ObservableProperty]
    public partial bool IsSceneActive { get; set; }

    [ObservableProperty]
    public partial string CleaningTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CleaningText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CleaningCountText { get; set; } = string.Empty;

    public bool HasResults => State is CleanupState.Ready or CleanupState.Cleaning;

    public bool IsNotAnalyzed => State == CleanupState.NotAnalyzed;

    public string FoundText => ByteSize.Format(FoundBytes);

    partial void OnFoundBytesChanged(long value) => OnPropertyChanged(nameof(FoundText));

    private bool CanAnalyze() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task AnalyzeAsync()
    {
        _cancellation = new CancellationTokenSource();
        State = CleanupState.Scanning;
        Progress = 0;
        ProgressText = "Preparando a análise...";

        try
        {
            var categories = _catalog.Build();
            var progress = new Progress<ScanProgress>(p =>
            {
                Progress = p.TotalCategories == 0 ? 100 : p.CompletedCategories * 100.0 / p.TotalCategories;
                ProgressText = string.IsNullOrEmpty(p.CurrentCategory) ? "Concluindo..." : $"Analisando {p.CurrentCategory}...";
            });

            var results = await _scanner.ScanAsync(categories, progress, _cancellation.Token);
            LoadResults(results);
            LastScan = DateTimeOffset.Now;
            State = CleanupState.Ready;
        }
        catch (OperationCanceledException)
        {
            // Cancelado: volta para o que havia antes.
        }
        finally
        {
            if (State == CleanupState.Scanning)
            {
                // Cancelou ou falhou: a tela nunca pode ficar presa em "analisando".
                State = Categories.Count > 0 ? CleanupState.Ready : CleanupState.NotAnalyzed;
            }

            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    private bool CanClean() => State == CleanupState.Ready && SelectedBytes > 0;

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        var selected = Categories.Where(c => c.IsSelected).ToList();
        var plan = CleanupPlan.From(selected.Select(c => c.Result), selected.Select(c => c.Id));
        if (plan.IsEmpty)
        {
            return;
        }

        var request = new ConfirmRequest(
            Title: $"Liberar {ByteSize.Format(plan.TotalBytes)}?",
            Message: "Estes itens serão apagados definitivamente. Arquivos em uso serão pulados.",
            Details: [.. plan.Categories.Select(c => $"{c.Category.Name}  ·  {ByteSize.Format(c.TotalBytes)}")],
            Warnings: [.. plan.Categories.Select(c => c.Category.Warning).OfType<string>().Distinct()],
            ConfirmText: "Limpar agora");
        if (!_dialogs.Confirm(request))
        {
            return;
        }

        var report = await RunCleanupAsync(plan, selected);
        if (report is null)
        {
            await AnalyzeAsync();
            return;
        }

        FreedBytes = report.FreedBytes;
        if (report.FreedBytes > 0)
        {
            _history.Add(new HistoryEntry(DateTimeOffset.Now, HistoryKind.Disco, report.FreedBytes, (int)Math.Min(int.MaxValue, report.DeletedItems), "Limpeza de arquivos"));
        }

        ResultTitle = null;
        ResultTitle = $"{ByteSize.Format(report.FreedBytes)} liberados";
        if (report.FreedBytes > 0 && !_interrupted)
        {
            CelebrationCount++;
        }

        var details = new List<string> { $"{report.DeletedItems:N0} itens apagados" };
        if (_interrupted)
        {
            details.Insert(0, "Você parou no meio");
        }

        if (report.SkippedCount > 0)
        {
            details.Add($"{report.SkippedCount:N0} em uso ou protegidos foram mantidos");
        }

        details.AddRange(report.Categories.Select(c => c.SkippedReason).OfType<string>());
        ResultDetail = string.Join("  ·  ", details);
        await AnalyzeAsync();
    }

    /// <summary>
    /// Roda a limpeza e conduz a animação. A tela avança uma categoria por vez, nunca à frente
    /// do que já foi apagado de verdade, e cada categoria fica pelo menos um instante na tela para
    /// que dê para ver o lixo saindo, mesmo quando o disco apaga tudo em milissegundos.
    /// </summary>
    private async Task<CleanupReport?> RunCleanupAsync(CleanupPlan plan, List<CategoryItemViewModel> selected)
    {
        var order = selected.Where(c => plan.Categories.Any(p => p.Category.Id == c.Id)).ToList();
        CleaningQueue.Clear();
        foreach (var item in order)
        {
            item.Phase = CleanPhase.Waiting;
            CleaningQueue.Add(item);
        }

        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        _interrupted = false;
        RemainingBytes = plan.TotalBytes;
        CleaningTitle = "Limpando seu PC";
        CleaningText = "Preparando a limpeza";
        CleaningCountText = $"0 de {order.Count}";
        Progress = 0;
        State = CleanupState.Cleaning;
        IsSceneActive = true;
        var reached = 0; // quantas categorias o executor já terminou de verdade
        var progress = new Progress<CleanupProgress>(p =>
        {
            var index = order.FindIndex(c => c.Name == p.CurrentCategory);
            reached = Math.Max(reached, index); // a categoria atual ainda pode estar no meio
        });

        var shown = 0;
        var removed = 0L;
        try
        {
            var work = _executor.ExecuteAsync(plan, progress, token);

            // Tempo mínimo da animação: cerca de 5 s no total, entre 0,75 s e 1,7 s por categoria,
            // mesmo quando o disco apaga tudo num piscar de olhos.
            var step = Math.Clamp(5200 / Math.Max(1, order.Count), 750, 1700);
            await Task.Delay(900);

            while (shown < order.Count && !token.IsCancellationRequested)
            {
                var item = order[shown];
                item.Phase = CleanPhase.Cleaning;
                CleaningText = $"Removendo {item.Name}";
                CleaningCountText = $"{shown + 1} de {order.Count}";

                // Espera o executor passar desta categoria (ou terminar tudo)
                while (!work.IsCompleted && reached <= shown)
                {
                    await Task.Delay(60);
                }

                if (work.IsCompleted && !work.IsCompletedSuccessfully)
                {
                    await work; // repassa o cancelamento ou o erro
                }

                // O contador desce aos poucos enquanto a categoria está na tela
                const int Ticks = 8;
                for (var tick = 1; tick <= Ticks; tick++)
                {
                    await Task.Delay(step / Ticks);
                    RemainingBytes = Math.Max(0, plan.TotalBytes - removed - (item.Bytes * tick / Ticks));
                    Progress = (shown + (tick / (double)Ticks)) * 100.0 / order.Count;
                }

                removed += item.Bytes;
                RemainingBytes = Math.Max(0, plan.TotalBytes - removed);
                item.Phase = CleanPhase.Done;
                CleaningPulse++;
                shown++;
                Progress = shown * 100.0 / order.Count;
            }

            var report = await work;
            _interrupted = report.Interrupted;
            RemainingBytes = _interrupted ? Math.Max(0, plan.TotalBytes - report.FreedBytes) : 0;
            await Task.Delay(400);
            IsSceneActive = false; // cena final: a tampa fecha e o check aparece
            CleaningTitle = _interrupted ? "Limpeza interrompida" : "Tudo limpo!";
            CleaningText = _interrupted
                ? $"{ByteSize.Format(report.FreedBytes)} liberados antes de parar"
                : $"{ByteSize.Format(report.FreedBytes)} liberados";
            CleaningCountText = $"{shown} de {order.Count}";
            await Task.Delay(2100);
            return report;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            IsSceneActive = false;
            foreach (var item in order)
            {
                item.Phase = CleanPhase.None;
            }

            CleaningQueue.Clear();
            _cancellation?.Dispose();
            _cancellation = null;
            State = CleanupState.Ready; // também quando falhou: a tela nunca fica presa em "limpando"
        }
    }

    [RelayCommand]
    private void Cancel() => _cancellation?.Cancel();

    [RelayCommand]
    private void DismissResult()
    {
        ResultTitle = null;
        ResultDetail = null;
    }

    [RelayCommand]
    private void SelectAll() => SetSelection(true);

    [RelayCommand]
    private void SelectNone() => SetSelection(false);

    [RelayCommand]
    private void RestartAsAdministrator() => _elevation.RestartAsAdministrator("limpeza");

    private void SetSelection(bool value)
    {
        foreach (var item in Categories.Where(c => c.IsAvailable))
        {
            item.IsSelected = value;
        }
    }

    private void LoadResults(IReadOnlyList<CategoryScanResult> results)
    {
        foreach (var item in Categories)
        {
            item.PropertyChanged -= OnItemChanged;
        }

        Categories.Clear();
        var saved = _settings.Current.SelectedCategories;
        foreach (var result in results.OrderBy(r => r.Category.Group).ThenByDescending(r => r.TotalBytes))
        {
            var selected = saved.Count > 0 ? saved.Contains(result.Category.Id) : result.Category.SelectedByDefault;
            var item = new CategoryItemViewModel(result, selected);
            item.PropertyChanged += OnItemChanged;
            Categories.Add(item);
        }

        FoundBytes = results.Where(r => r.CanClean).Sum(r => r.TotalBytes);
        var total = Math.Max(1, FoundBytes);
        Groups = [.. Categories
            .Where(c => c.IsAvailable)
            .GroupBy(c => c.GroupName)
            .Select(g => (Name: g.Key, Bytes: g.Sum(c => c.Bytes)))
            .Where(g => g.Bytes > 0)
            .OrderByDescending(g => g.Bytes)
            .Select((g, i) => new GroupSummary(g.Name, ByteSize.Format(g.Bytes), (double)g.Bytes / total, i))];
        HasElevationNeeded = results.Any(r => r.NeedsElevation);
        UpdateSelection();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CategoryItemViewModel.IsSelected))
        {
            return;
        }

        UpdateSelection();
        var ids = Categories.Where(c => c.IsSelected).Select(c => c.Id).ToList();
        _settings.Update(s => s with { SelectedCategories = ids });
    }

    private void UpdateSelection()
    {
        var selected = Categories.Where(c => c.IsSelected).ToList();
        SelectedBytes = selected.Sum(c => c.Bytes);
        SelectionText = selected.Count == 0
            ? "Nenhuma categoria selecionada"
            : $"{ByteSize.Format(SelectedBytes)} em {selected.Count} {(selected.Count == 1 ? "categoria" : "categorias")}";
    }
}

/// <summary>Uma fatia da barra de composição. <see cref="Index"/> escolhe a cor.</summary>
public sealed record GroupSummary(string Name, string SizeText, double Fraction, int Index);
