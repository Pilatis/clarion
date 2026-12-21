using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;
using Clarion.Core.Formatting;
using Clarion.Core.Processes;

namespace Clarion.App.ViewModels;

/// <summary>Como ordenar a lista de processos.</summary>
public enum ProcessSort
{
    Memory,
    Cpu,
    Name,
}

/// <summary>Tela de processos: tudo que está aberto, agrupado por programa, com ações.</summary>
public sealed partial class ProcessesViewModel : ObservableObject
{
    private static readonly string s_self = System.Diagnostics.Process.GetCurrentProcess().ProcessName;

    private readonly UsageService _usage;
    private readonly AppIconService _icons;
    private readonly IProcessActions _actions;
    private readonly DialogService _dialogs;
    private readonly Dictionary<string, AppUsageItem> _byName = new(StringComparer.OrdinalIgnoreCase);

    public ProcessesViewModel(UsageService usage, MemoryViewModel memory, AppIconService icons, IProcessActions actions, DialogService dialogs)
    {
        _usage = usage;
        _icons = icons;
        _actions = actions;
        _dialogs = dialogs;
        Memory = memory;

        var view = (ListCollectionView)CollectionViewSource.GetDefaultView(Items);
        view.Filter = Matches;
        view.IsLiveSorting = true;
        view.IsLiveFiltering = true;
        view.LiveSortingProperties.Add(nameof(AppUsageItem.MemoryBytes));
        view.LiveSortingProperties.Add(nameof(AppUsageItem.CpuPercent));
        ItemsView = view;
        ApplySort();

        _usage.Updated += (_, snapshot) => Apply(snapshot);
        Memory.ExcludedChanged += (_, _) =>
        {
            foreach (var item in Items)
            {
                item.IsIgnored = Memory.IsExcluded(item.Name);
            }
        };
    }

    public MemoryViewModel Memory { get; }

    public ObservableCollection<AppUsageItem> Items { get; } = [];

    public ICollectionView ItemsView { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EndCommand), nameof(TrimCommand), nameof(OpenLocationCommand), nameof(ToggleIgnoreCommand), nameof(SetPriorityCommand))]
    public partial AppUsageItem? Selected { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ProcessSort Sort { get; set; } = ProcessSort.Memory;

    [ObservableProperty]
    public partial string Summary { get; set; } = "Lendo os processos...";

    [ObservableProperty]
    public partial string CpuText { get; set; } = "-";

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    public bool HasSelection => Selected is not null;

    public void Start() => _usage.Start();

    public void Stop() => _usage.Stop();

    partial void OnSelectedChanged(AppUsageItem? value) => OnPropertyChanged(nameof(HasSelection));

    partial void OnSearchChanged(string value) => ItemsView.Refresh();

    partial void OnSortChanged(ProcessSort value) => ApplySort();

    private bool HasSelected() => Selected is not null;

    private bool CanEndSelected() => Selected is { CanEnd: true };

    [RelayCommand(CanExecute = nameof(CanEndSelected))]
    private void End()
    {
        if (Selected is not { } item)
        {
            return;
        }

        var request = new ConfirmRequest(
            Title: $"Finalizar {item.DisplayName}?",
            Message: "O programa fecha na hora, sem salvar. Qualquer trabalho não salvo nele será perdido.",
            Details: [$"{item.CountText}  ·  {item.MemoryText}"],
            Warnings: [],
            ConfirmText: "Finalizar");
        if (!_dialogs.Confirm(request))
        {
            return;
        }

        var result = _actions.EndProgram(item.Name);
        Report(result, $"{item.DisplayName} foi finalizado", "finalizar", ToastGlyph.Power);
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Trim()
    {
        if (Selected is not { } item)
        {
            return;
        }

        var before = item.MemoryBytes;
        var result = _actions.TrimMemory(item.Name);
        Report(result, $"Memória de {item.DisplayName} liberada (antes: {ByteSize.Format(before)})", "liberar a memória de", ToastGlyph.Memory);
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void SetPriority(ProgramPriority priority)
    {
        if (Selected is not { } item)
        {
            return;
        }

        var label = priority switch
        {
            ProgramPriority.Low => "baixa",
            ProgramPriority.BelowNormal => "abaixo do normal",
            ProgramPriority.AboveNormal => "acima do normal",
            ProgramPriority.High => "alta",
            _ => "normal",
        };
        Report(_actions.SetPriority(item.Name, priority), $"Prioridade de {item.DisplayName}: {label}", "mudar a prioridade de", ToastGlyph.Done);
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void OpenLocation()
    {
        if (Selected is not { HasPath: true } item)
        {
            ShowStatus("O Windows não mostra onde fica este programa.", error: true);
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.Path}\"") { UseShellExecute = true })?.Dispose();
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void ToggleIgnore()
    {
        if (Selected is { } item)
        {
            Memory.SetExcluded(item.Name, !item.IsIgnored);
            ShowStatus(item.IsIgnored
                ? $"{item.DisplayName} não será tocado pela limpeza de memória"
                : $"{item.DisplayName} voltou para a limpeza de memória", error: false, ToastGlyph.Shield);
        }
    }

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    private void Report(ProcessActionResult result, string success, string verb, ToastGlyph glyph)
    {
        if (result.Affected > 0)
        {
            ShowStatus(result.Failed > 0 ? $"{success}. {result.Failed} processos não deixaram." : success, error: false, glyph);
        }
        else
        {
            var name = Selected?.DisplayName ?? "o programa";
            ShowStatus($"Não foi possível {verb} {name}. Ele pode ser do sistema ou exigir administrador.", error: true);
        }
    }

    private void ShowStatus(string text, bool error, ToastGlyph glyph = ToastGlyph.Done)
    {
        // Limpa antes, para o mesmo aviso repetido aparecer (e animar) de novo
        StatusText = null;
        StatusIsError = error;
        StatusGlyph = glyph;
        StatusText = text;
    }

    /// <summary>O desenho do aviso, de acordo com a ação.</summary>
    [ObservableProperty]
    public partial ToastGlyph StatusGlyph { get; set; }

    private void Apply(UsageSnapshot snapshot)
    {
        var maxMemory = snapshot.Apps.Count == 0 ? 0 : snapshot.Apps.Max(a => a.WorkingSetBytes);
        var maxCpu = snapshot.Apps.Count == 0 ? 0 : Math.Max(1, snapshot.Apps.Max(a => a.CpuPercent));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var usage in snapshot.Apps)
        {
            seen.Add(usage.Name);
            if (!_byName.TryGetValue(usage.Name, out var item))
            {
                item = new AppUsageItem(usage.Name)
                {
                    CanEnd = _actions.CanEnd(usage.Name),
                    Badge = Clarion.Core.Processes.SystemProcesses.IsProtected(usage.Name)
                        ? "do Windows"
                        : string.Equals(usage.Name, s_self, StringComparison.OrdinalIgnoreCase) ? "este app" : null,
                };
                _byName[usage.Name] = item;
                Items.Add(item);
            }

            item.Update(usage, _icons.GetDisplayName(usage.Name, usage.Path), _icons.GetIcon(usage.Path), maxMemory, maxCpu);
            item.IsIgnored = Memory.IsExcluded(usage.Name);
        }

        foreach (var gone in _byName.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            var item = _byName[gone];
            _byName.Remove(gone);
            Items.Remove(item);
            if (ReferenceEquals(Selected, item))
            {
                Selected = null;
            }
        }

        CpuText = Clarion.Core.Formatting.Percent.Format(snapshot.CpuPercent);
        Summary = $"{snapshot.Apps.Count} programas · {snapshot.ProcessCount} processos · {ByteSize.Format(snapshot.Apps.Sum(a => a.WorkingSetBytes))} em uso";
        EndCommand.NotifyCanExecuteChanged();
    }

    private void ApplySort()
    {
        ItemsView.SortDescriptions.Clear();
        switch (Sort)
        {
            case ProcessSort.Cpu:
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(AppUsageItem.CpuPercent), ListSortDirection.Descending));
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(AppUsageItem.MemoryBytes), ListSortDirection.Descending));
                break;
            case ProcessSort.Name:
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(AppUsageItem.DisplayName), ListSortDirection.Ascending));
                break;
            default:
                ItemsView.SortDescriptions.Add(new SortDescription(nameof(AppUsageItem.MemoryBytes), ListSortDirection.Descending));
                break;
        }
    }

    private bool Matches(object obj) =>
        string.IsNullOrWhiteSpace(Search)
        || (obj is AppUsageItem item
            && (item.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)
                || item.DisplayName.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)));
}
