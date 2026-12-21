using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Clarion.Core.Formatting;
using Clarion.Core.Processes;

namespace Clarion.App.ViewModels;

/// <summary>
/// Um programa nas telas de Análise e Processos. É atualizado no lugar a cada leitura,
/// para a lista não piscar nem perder a seleção.
/// </summary>
public sealed partial class AppUsageItem(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    public partial string DisplayName { get; set; } = name;

    [ObservableProperty]
    public partial ImageSource? Icon { get; set; }

    [ObservableProperty]
    public partial string? Path { get; set; }

    [ObservableProperty]
    public partial int ProcessCount { get; set; }

    [ObservableProperty]
    public partial long MemoryBytes { get; set; }

    [ObservableProperty]
    public partial double CpuPercent { get; set; }

    [ObservableProperty]
    public partial double MemoryFraction { get; set; }

    [ObservableProperty]
    public partial double CpuFraction { get; set; }

    [ObservableProperty]
    public partial bool IsIgnored { get; set; }

    [ObservableProperty]
    public partial bool CanEnd { get; set; }

    [ObservableProperty]
    public partial int Rank { get; set; }

    public string MemoryText => ByteSize.Format(MemoryBytes);

    public string CpuText => CpuKnown ? Clarion.Core.Formatting.Percent.Format(CpuPercent) : "—";

    /// <summary>Falso quando o Windows não deixa ler a CPU deste programa.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CpuText))]
    public partial bool CpuKnown { get; set; } = true;

    /// <summary>Selo ao lado do nome: "do Windows" para processos do sistema, "este app" para o Clarion.</summary>
    [ObservableProperty]
    public partial string? Badge { get; set; }

    public string CountText => ProcessCount == 1 ? $"{Name}.exe" : $"{Name}.exe · {ProcessCount} processos";

    public string Initial => DisplayName.Length > 0 ? DisplayName[..1].ToUpperInvariant() : "?";

    public bool HasIcon => Icon is not null;

    public bool HasPath => !string.IsNullOrEmpty(Path);

    public void Update(AppUsage usage, string displayName, ImageSource? icon, long maxMemory, double maxCpu)
    {
        ArgumentNullException.ThrowIfNull(usage);
        DisplayName = displayName;
        Icon = icon;
        Path = usage.Path;
        ProcessCount = usage.ProcessCount;
        MemoryBytes = usage.WorkingSetBytes;
        CpuPercent = usage.CpuPercent;
        CpuKnown = usage.CpuKnown;
        MemoryFraction = maxMemory <= 0 ? 0 : (double)usage.WorkingSetBytes / maxMemory;
        CpuFraction = maxCpu <= 0 ? 0 : usage.CpuPercent / maxCpu;
    }

    partial void OnMemoryBytesChanged(long value) => OnPropertyChanged(nameof(MemoryText));

    partial void OnCpuPercentChanged(double value) => OnPropertyChanged(nameof(CpuText));

    partial void OnProcessCountChanged(int value) => OnPropertyChanged(nameof(CountText));

    partial void OnDisplayNameChanged(string value) => OnPropertyChanged(nameof(Initial));

    partial void OnIconChanged(ImageSource? value) => OnPropertyChanged(nameof(HasIcon));

    partial void OnPathChanged(string? value) => OnPropertyChanged(nameof(HasPath));
}
