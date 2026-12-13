using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Limpador.Core.Formatting;
using Limpador.Core.History;

namespace Limpador.App.ViewModels;

/// <summary>Uma barra do gráfico do histórico (um dia).</summary>
public sealed record BarPoint(string Label, double Value, string Tooltip);

/// <summary>Uma linha da lista das últimas limpezas.</summary>
public sealed record HistoryRow(string Title, string Detail, string SizeText, string Glyph, bool IsDisk);

/// <summary>Histórico de limpezas: totais, gráfico dos últimos 30 dias e as mais recentes.</summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    private const int Days = 30;
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");
    private readonly CleanupHistory _history;

    public HistoryViewModel(CleanupHistory history)
    {
        _history = history;
        _history.Added += (_, _) => Application.Current?.Dispatcher.BeginInvoke(Refresh);
        Refresh();
    }

    [ObservableProperty]
    public partial long DiskTotal { get; set; }

    [ObservableProperty]
    public partial long MemoryTotal { get; set; }

    [ObservableProperty]
    public partial int DiskCount { get; set; }

    [ObservableProperty]
    public partial int MemoryCount { get; set; }

    [ObservableProperty]
    public partial string SinceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MonthText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<BarPoint> Bars { get; set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public ObservableCollection<HistoryRow> Recent { get; } = [];

    public void Refresh()
    {
        var entries = _history.Entries;
        IsEmpty = entries.Count == 0;
        DiskTotal = _history.TotalFreed(HistoryKind.Disco);
        MemoryTotal = _history.TotalFreed(HistoryKind.Memoria);
        DiskCount = _history.Count(HistoryKind.Disco);
        MemoryCount = _history.Count(HistoryKind.Memoria);
        SinceText = entries.Count == 0
            ? "Suas limpezas aparecem aqui."
            : $"desde {entries[^1].When.ToLocalTime().ToString("d 'de' MMMM 'de' yyyy", s_culture)}";

        var now = DateTimeOffset.Now;
        var daily = _history.Daily(Days, DateOnly.FromDateTime(now.DateTime), now.Offset);
        Bars = [.. daily.Select(d => new BarPoint(
            d.Day.ToString("dd/MM", s_culture),
            d.DiskBytes,
            d.DiskBytes > 0 ? $"{d.Day.ToString("d 'de' MMM", s_culture)}: {ByteSize.Format(d.DiskBytes)} liberados" : $"{d.Day.ToString("d 'de' MMM", s_culture)}: nenhuma limpeza"))];
        var month = daily.Sum(d => d.DiskBytes);
        MonthText = month > 0 ? $"{ByteSize.Format(month)} nos últimos 30 dias" : "Nenhuma limpeza de disco nos últimos 30 dias";

        Recent.Clear();
        foreach (var e in entries.Take(6))
        {
            var isDisk = e.Kind == HistoryKind.Disco;
            var when = e.When.ToLocalTime();
            var day = when.Date == now.Date ? "Hoje" : when.Date == now.Date.AddDays(-1) ? "Ontem" : when.ToString("d 'de' MMM", s_culture);
            var detail = isDisk ? $"{day} às {when:HH:mm}  ·  {e.Items:N0} itens" : $"{day} às {when:HH:mm}  ·  {e.Origin}";
            Recent.Add(new HistoryRow(isDisk ? "Disco" : "Memória", detail, ByteSize.Format(e.FreedBytes), isDisk ? "" : "", isDisk));
        }
    }
}
