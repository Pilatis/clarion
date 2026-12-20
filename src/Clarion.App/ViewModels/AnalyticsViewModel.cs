using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Formatting;

namespace Clarion.App.ViewModels;

/// <summary>Tela de análise: CPU e memória ao longo do tempo e os programas que mais pesam.</summary>
public sealed partial class AnalyticsViewModel : ObservableObject
{
    private const int HistorySize = 60; // 2 minutos com leitura a cada 2 s
    private const int TopCount = 8;
    private const int SliceCount = 5;

    private readonly UsageService _usage;
    private readonly AppIconService _icons;
    private UsageSnapshot? _last;

    public AnalyticsViewModel(UsageService usage, MemoryViewModel memory, AppIconService icons)
    {
        _usage = usage;
        _icons = icons;
        Memory = memory;
        _usage.Updated += (_, snapshot) => Apply(snapshot);
        Memory.ExcludedChanged += (_, _) => RefreshIgnored();
    }

    public event EventHandler<string>? NavigateRequested;

    public MemoryViewModel Memory { get; }

    public int HistoryCapacity => HistorySize;

    public ObservableCollection<double> CpuHistory { get; } = [];

    public ObservableCollection<double> MemoryHistory { get; } = [];

    public ObservableCollection<AppUsageItem> TopApps { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<GroupSummary> MemorySlices { get; set; } = [];

    [ObservableProperty]
    public partial double CpuPercent { get; set; }

    [ObservableProperty]
    public partial double CpuPeak { get; set; }

    [ObservableProperty]
    public partial int ProcessCount { get; set; }

    [ObservableProperty]
    public partial int AppCount { get; set; }

    [ObservableProperty]
    public partial string HeaviestName { get; set; } = "-";

    [ObservableProperty]
    public partial string HeaviestText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AppsMemoryText { get; set; } = "-";

    [ObservableProperty]
    public partial bool SortByCpu { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; } = true;

    public string CpuText => Clarion.Core.Formatting.Percent.Format(CpuPercent);

    public string CpuPeakText => $"pico de {CpuPeak:0}% nos últimos 2 min";

    public void Start() => _usage.Start();

    public void Stop() => _usage.Stop();

    [RelayCommand]
    private void ToggleIgnore(AppUsageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        Memory.SetExcluded(item.Name, !item.IsIgnored);
    }

    [RelayCommand]
    private void OpenProcesses() => NavigateRequested?.Invoke(this, "processos");

    partial void OnCpuPercentChanged(double value) => OnPropertyChanged(nameof(CpuText));

    partial void OnCpuPeakChanged(double value) => OnPropertyChanged(nameof(CpuPeakText));

    partial void OnSortByCpuChanged(bool value)
    {
        if (_last is not null)
        {
            Apply(_last, record: false);
        }
    }

    private void Apply(UsageSnapshot snapshot, bool record = true)
    {
        _last = snapshot;
        IsLoading = false;
        if (record)
        {
            CpuPercent = snapshot.CpuPercent;
            Push(CpuHistory, snapshot.CpuPercent);
            Push(MemoryHistory, Memory.UsedPercent);
            CpuPeak = CpuHistory.Count == 0 ? 0 : CpuHistory.Max();
        }

        ProcessCount = snapshot.ProcessCount;
        AppCount = snapshot.Apps.Count;
        var totalMemory = snapshot.Apps.Sum(a => a.WorkingSetBytes);
        AppsMemoryText = ByteSize.Format(totalMemory);

        if (snapshot.Apps.Count > 0)
        {
            var heaviest = snapshot.Apps[0];
            HeaviestName = _icons.GetDisplayName(heaviest.Name, heaviest.Path);
            HeaviestText = $"{ByteSize.Format(heaviest.WorkingSetBytes)} em {heaviest.ProcessCount} {(heaviest.ProcessCount == 1 ? "processo" : "processos")}";
        }

        var ordered = SortByCpu
            ? snapshot.Apps.OrderByDescending(a => a.CpuPercent).ThenByDescending(a => a.WorkingSetBytes).ToList()
            : [.. snapshot.Apps];
        var top = ordered.Take(TopCount).ToList();
        var maxMemory = top.Count == 0 ? 0 : top.Max(a => a.WorkingSetBytes);
        var maxCpu = top.Count == 0 ? 0 : Math.Max(1, top.Max(a => a.CpuPercent));

        while (TopApps.Count > top.Count)
        {
            TopApps.RemoveAt(TopApps.Count - 1);
        }

        for (var i = 0; i < top.Count; i++)
        {
            var usage = top[i];
            AppUsageItem item;
            if (i < TopApps.Count && string.Equals(TopApps[i].Name, usage.Name, StringComparison.OrdinalIgnoreCase))
            {
                item = TopApps[i];
            }
            else
            {
                item = new AppUsageItem(usage.Name);
                if (i < TopApps.Count)
                {
                    TopApps[i] = item;
                }
                else
                {
                    TopApps.Add(item);
                }
            }

            item.Update(usage, _icons.GetDisplayName(usage.Name, usage.Path), _icons.GetIcon(usage.Path), maxMemory, maxCpu);
            item.Rank = i + 1;
            item.IsIgnored = Memory.IsExcluded(usage.Name);
        }

        // Fatias de memória: os 5 maiores e "Outros".
        var byMemory = snapshot.Apps;
        var slices = byMemory.Take(SliceCount)
            .Select((a, i) => new GroupSummary(_icons.GetDisplayName(a.Name, a.Path), ByteSize.Format(a.WorkingSetBytes), totalMemory == 0 ? 0 : (double)a.WorkingSetBytes / totalMemory, i))
            .ToList();
        var rest = byMemory.Skip(SliceCount).Sum(a => a.WorkingSetBytes);
        if (rest > 0)
        {
            slices.Add(new GroupSummary("Outros", ByteSize.Format(rest), totalMemory == 0 ? 0 : (double)rest / totalMemory, SliceCount));
        }

        MemorySlices = slices;
    }

    private void RefreshIgnored()
    {
        foreach (var item in TopApps)
        {
            item.IsIgnored = Memory.IsExcluded(item.Name);
        }
    }

    private static void Push(ObservableCollection<double> history, double value)
    {
        history.Add(value);
        while (history.Count > HistorySize)
        {
            history.RemoveAt(0);
        }
    }
}
