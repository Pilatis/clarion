using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Security;
using Clarion.Core.Startup;
using Microsoft.Win32;

namespace Clarion.App.ViewModels;

public enum ProtectionTab
{
    Overview,
    Review,
    History,
}

/// <summary>Uma linha de "O que está sendo vigiado".</summary>
public sealed record WatchRow(string Glyph, string Title, string Detail, string Badge, ProtectionTone Tone, int Index);

/// <summary>Uma ameaça que o Defender ainda não resolveu.</summary>
public sealed record ThreatRow(string Name, string Folder, string Kind, int Index);

/// <summary>Um item em que o Clarion ficou em dúvida.</summary>
public sealed record ReviewRow(ReviewEntry Entry, string Name, ImageSource? Icon, int Index)
{
    public string Path => Entry.Item.Path;

    /// <summary>O que aparece embaixo do nome: o arquivo ou, num script, o comando.</summary>
    public string Where => Entry.Item.IsScript ? Entry.Item.Startup!.Command : Path;

    public bool CanScanFile => !Entry.Item.IsScript;

    public string Reason => string.Join(". ", Entry.Item.Reasons) + ".";

    public bool IsSuspicious => Entry.Item.Level == RiskLevel.Suspicious;

    public string Badge => IsSuspicious ? "Suspeito" : "Vale conferir";

    public bool IsStartup => Entry.Item.Startup is not null;

    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
}

/// <summary>Um item isolado pelo Defender.</summary>
public sealed record QuarantineRow(ThreatDetection Detection, string Name, string Folder, string Kind, string When, int Index);

/// <summary>Uma linha do histórico.</summary>
public sealed record ProtectionHistoryRow(string Glyph, string Title, string Detail, string When, bool IsProblem, int Index);

/// <summary>Um app que a pessoa disse que é dela.</summary>
public sealed record TrustedRow(string Key, string Name, string Folder);

public sealed partial class ProtectionViewModel
{
    private const int MaxHistory = 30;

    private readonly AppIconService _icons;
    private readonly IStartupPrograms _startup;
    private readonly FileRecycler _recycler;

    [ObservableProperty]
    public partial ProtectionTab Tab { get; set; }

    [ObservableProperty]
    public partial int ThreatCount { get; set; }

    [ObservableProperty]
    public partial int ReviewCount { get; set; }

    [ObservableProperty]
    public partial int QuarantineCount { get; set; }

    [ObservableProperty]
    public partial int TrustedCount { get; set; }

    /// <summary>A última olhada ainda está rodando.</summary>
    [ObservableProperty]
    public partial bool IsReviewing { get; set; }

    /// <summary>Um pedido ao Defender que não é verificação (atualizar, remover, restaurar) está rodando.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UpdateSignaturesCommand), nameof(RemoveThreatsCommand), nameof(ScanOfflineCommand), nameof(RestoreCommand))]
    public partial bool IsWorking { get; set; }

    [ObservableProperty]
    public partial string WorkingText { get; set; } = string.Empty;

    /// <summary>O Windows não deixou ler o que o Defender achou.</summary>
    [ObservableProperty]
    public partial bool HistoryUnavailable { get; set; }

    public string SwitchText => IsOn ? "Proteção ligada" : "Proteção desligada";

    /// <summary>Com outro antivírus, ou sem resposta do Windows, não há o que pedir ao Defender.</summary>
    public bool ShowScanButtons => CanUseDefender && !IsScanning;

    public bool HasThreats => ThreatCount > 0;

    public bool HasTrusted => TrustedCount > 0;

    public bool ShowNothingToReview => _service.Review is not null && !IsReviewing && ReviewCount == 0;

    public bool ShowNothingIsolated => _service.Detections is not null && QuarantineCount == 0;

    public int FindingCount => ThreatCount + ReviewCount;

    public string ReviewTabText => FindingCount == 0 ? "Para revisar" : $"Para revisar ({FindingCount})";

    public string ReviewHint => _service.Review is null
        ? "O que o Clarion quer te perguntar"
        : ReviewCount switch
        {
            0 => "Nada para revisar",
            1 => "1 item espera a sua resposta",
            _ => $"{ReviewCount} itens esperam a sua resposta",
        };

    public string QuarantineHint => QuarantineCount switch
    {
        0 => "Nada isolado",
        1 => "1 item isolado",
        _ => $"{QuarantineCount} itens isolados",
    };

    public ObservableCollection<WatchRow> Watches { get; } = [];

    public ObservableCollection<ThreatRow> Threats { get; } = [];

    public ObservableCollection<ReviewRow> ReviewItems { get; } = [];

    public ObservableCollection<QuarantineRow> Quarantine { get; } = [];

    public ObservableCollection<ProtectionHistoryRow> History { get; } = [];

    public ObservableCollection<TrustedRow> Trusted { get; } = [];

    /// <summary>Abre a página Proteção na aba certa. Usado pelo cartão e pelos avisos.</summary>
    [RelayCommand]
    private void OpenTab(ProtectionTab tab)
    {
        Tab = tab;
        NavigateRequested?.Invoke(this, "protecao");
    }

    [RelayCommand]
    private async Task ReviewAsync()
    {
        if (IsReviewing)
        {
            return;
        }

        IsReviewing = true;
        RenderPage();
        try
        {
            await _service.ReviewAsync();
            _reviewed = DateTime.UtcNow;
        }
        finally
        {
            IsReviewing = false;
            RenderPage();
        }
    }

    // ---------- Verificar um arquivo ou pasta ----------

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanFileAsync()
    {
        var dialog = new OpenFileDialog { Title = "Escolha o arquivo para verificar", Filter = "Todos os arquivos|*.*", DereferenceLinks = false };
        if (dialog.ShowDialog() == true)
        {
            await ScanAsync(ScanKind.Custom, dialog.FileName);
        }
    }

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanFolderAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Escolha a pasta para verificar" };
        if (dialog.ShowDialog() == true)
        {
            await ScanAsync(ScanKind.Custom, dialog.FolderName);
        }
    }

    [RelayCommand(CanExecute = nameof(CanScanItem))]
    private Task ScanItemAsync(ReviewRow? row) => row is null ? Task.CompletedTask : ScanAsync(ScanKind.Custom, row.Path);

    private bool CanScanItem(ReviewRow? row) => CanScan();

    // ---------- Pedidos ao Defender ----------

    private bool CanAsk() => CanScan() && !IsWorking;

    private bool CanRestore(QuarantineRow? row) => !IsScanning && !IsWorking;

    private bool CanRemoveThreats() => !IsScanning && !IsWorking;

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private async Task UpdateSignaturesAsync()
    {
        var before = _service.Reading?.Defender?.SignaturesUpdated;
        var outcome = await AskAsync("Atualizando a lista de vírus", DefenderScanner.UpdateAsync);
        var after = _service.Reading?.Defender?.SignaturesUpdated;
        Finish(outcome, "A lista não foi atualizada.",
            after > before ? "Lista de vírus atualizada." : "A lista de vírus já era a mais nova.",
            "Não deu para atualizar. Confira a internet e tente de novo.");
    }

    [RelayCommand(CanExecute = nameof(CanRemoveThreats))]
    private async Task RemoveThreatsAsync()
    {
        var threats = _service.Reading?.Threats ?? [];
        if (threats.Count == 0 || !_dialogs.Confirm(new ConfirmRequest(
            threats.Count == 1 ? "Remover a ameaça?" : $"Remover as {threats.Count} ameaças?",
            "O Defender vai tirar do PC o que está nesta lista.",
            [.. threats.Select(t => $"{t.Path ?? t.Name} ({ThreatNames.Describe(t.Name)})")],
            _elevation.IsAdministrator ? [] : ["O Windows vai pedir a permissão de administrador."],
            "Remover")))
        {
            return;
        }

        var outcome = await AskAsync("Removendo as ameaças", DefenderScanner.RemoveThreatsAsync);
        var left = _service.Reading?.Threats?.Count;
        if (outcome == DefenderOutcome.Done && left is > 0)
        {
            outcome = DefenderOutcome.Failed;
        }

        Finish(outcome, "Nada foi removido.",
            threats.Count == 1 ? "Ameaça removida." : $"{threats.Count} ameaças removidas.",
            "O Defender não conseguiu remover tudo. Reinicie o PC e tente a verificação offline.",
            "Remoção de ameaças");
    }

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private async Task ScanOfflineAsync()
    {
        if (!_dialogs.Confirm(new ConfirmRequest(
            "Reiniciar e verificar agora?",
            "O Defender olha o PC antes de o Windows abrir, para achar vírus que se escondem com ele ligado.",
            ["O PC reinicia em seguida", "Leva uns 15 minutos", "No fim, o Windows abre sozinho"],
            ["Salve o que estiver aberto antes de continuar."],
            "Reiniciar e verificar")))
        {
            return;
        }

        var outcome = await AskAsync("Pedindo a verificação offline", DefenderScanner.ScanOfflineAsync);
        Finish(outcome, "O PC não vai reiniciar.", "O PC vai reiniciar para a verificação.",
            "O Windows não aceitou a verificação offline neste PC.", "Verificação offline");
    }

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task RestoreAsync(QuarantineRow? row)
    {
        if (row is null || !_dialogs.Confirm(new ConfirmRequest(
            $"Restaurar {row.Name}?",
            "Ele volta para o lugar de antes e poderá ser aberto.",
            [row.Detection.Path ?? row.Detection.ThreatName, $"Motivo: {row.Kind} ({row.Detection.ThreatName})"],
            ["Só restaure se tiver certeza de que foi engano.", "O Defender pode isolar o arquivo de novo."],
            "Restaurar")))
        {
            return;
        }

        var outcome = await AskAsync($"Restaurando {row.Name}", () => DefenderScanner.RestoreAsync(row.Detection));
        Finish(outcome, "Nada foi restaurado.", $"{row.Name} voltou para o lugar de antes.",
            "O Defender não restaurou. O item pode já ter sido apagado da quarentena.", $"Restaurar {row.Name}");
    }

    private async Task<DefenderOutcome> AskAsync(string text, Func<Task<DefenderOutcome>> request)
    {
        WorkingText = text;
        IsWorking = true;
        try
        {
            var outcome = await request();
            await _service.RefreshAsync();
            return outcome;
        }
        finally
        {
            IsWorking = false;
        }
    }

    private void Finish(DefenderOutcome outcome, string refused, string done, string failed, string? logTitle = null)
    {
        var refusal = ExplainRefusal(outcome, refused);
        var isError = outcome != DefenderOutcome.Done;
        var text = refusal ?? (isError ? failed : done);
        Show(text, isError);
        if (logTitle is not null && refusal is null)
        {
            _service.Log(logTitle, text, isError);
        }
    }

    // ---------- Itens para revisar ----------

    [RelayCommand]
    private void Trust(ReviewRow? row)
    {
        if (row is not null)
        {
            _service.Trust(row.Entry);
            Show($"Anotado: {row.Name} é seu. Só pergunto de novo se o arquivo mudar.");
        }
    }

    [RelayCommand]
    private async Task UntrustAsync(TrustedRow? row)
    {
        if (row is not null)
        {
            _service.Untrust(row.Key);
            await ReviewAsync();
        }
    }

    [RelayCommand]
    private void DisableStartup(ReviewRow? row)
    {
        if (row?.Entry.Item.Startup is not { } entry)
        {
            return;
        }

        if (!_startup.SetEnabled(entry, false))
        {
            Show($"Não deu para desligar {row.Name}. Ele vale para todos os usuários e pede administrador.", error: true);
            return;
        }

        _service.Forget(row.Entry);
        _service.Log($"{row.Name} não abre mais com o Windows", "Você desligou pela Proteção. Dá para religar em Inicialização.");
        Show($"{row.Name} não abre mais com o Windows.");
    }

    [RelayCommand]
    private void Recycle(ReviewRow? row)
    {
        if (row is null || !_dialogs.Confirm(new ConfirmRequest(
            $"Mandar {row.Name} para a Lixeira?",
            "Dá para trazer de volta pela Lixeira do Windows.",
            [row.Path],
            [],
            "Mandar para a Lixeira")))
        {
            return;
        }

        if (!_recycler.SendToRecycleBin(row.Path))
        {
            Show($"Não deu para mover {row.Name}. Ele pode estar aberto.", error: true);
            return;
        }

        _service.Forget(row.Entry);
        _service.Log($"{row.Name} foi para a Lixeira", row.Path);
        Show($"{row.Name} foi para a Lixeira.");
    }

    [RelayCommand]
    private static void ShowInFolder(ReviewRow? row)
    {
        if (row is not null && File.Exists(row.Path))
        {
            FileActions.ShowInFolder(row.Path);
        }
    }

    // ---------- Montagem ----------

    private void RenderPage()
    {
        var threats = _service.Reading?.Threats ?? [];
        var review = Doubts();
        var quarantine = _service.Detections?.Where(d => d.Status == DetectionStatus.Quarantined).ToList() ?? [];

        ThreatCount = threats.Count;
        ReviewCount = review.Count;
        QuarantineCount = quarantine.Count;
        TrustedCount = _service.Trusted.Count;
        HistoryUnavailable = _service.Reading is not null && _service.Detections is null;
        foreach (var name in (string[])[nameof(FindingCount), nameof(ReviewTabText), nameof(ReviewHint), nameof(QuarantineHint), nameof(SwitchText), nameof(ShowScanButtons), nameof(HasThreats),
            nameof(HasTrusted), nameof(ShowNothingToReview), nameof(ShowNothingIsolated)])
        {
            OnPropertyChanged(name);
        }

        Replace(Watches, BuildWatches());
        Replace(Threats, threats.Select((t, i) => new ThreatRow(t.FileName ?? t.Name, FolderOf(t.Path), ThreatNames.Describe(t.Name), i)));
        Replace(ReviewItems, review.Select((e, i) =>
            new ReviewRow(e, _icons.GetDisplayName(e.Item.Startup?.Name ?? e.Item.FileName, e.Item.Startup is null ? null : e.Item.Path), _icons.GetIcon(e.Item.Path), i)));
        Replace(Quarantine, quarantine.Select((d, i) =>
            new QuarantineRow(d, d.FileName ?? d.ThreatName, FolderOf(d.Path), ThreatNames.Describe(d.ThreatName), DayAndTime(d.When), i)));
        Replace(History, BuildHistory());
        Replace(Trusted, _service.Trusted.Select(key =>
        {
            var path = RiskReview.TrustedPath(key);
            return new TrustedRow(key, ShortName(path).ToLower(s_culture), FolderOf(path));
        }));
    }

    /// <summary>Os itens para revisar, sem os que o Defender já confirmou como ameaça.</summary>
    private List<ReviewEntry> Doubts()
    {
        var threats = (_service.Reading?.Threats ?? []).Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _service.Review?.Items.Where(e => !threats.Contains(e.Item.Path)).ToList() ?? [];
    }

    private IEnumerable<WatchRow> BuildWatches()
    {
        var defender = _service.Reading?.Defender is { AntivirusEnabled: true, IsPassive: false } on ? on : null;
        var antivirus = _service.AntivirusState;
        var (virusBadge, virusTone) = antivirus switch
        {
            ProtectionState.Protected => ("Em dia", ProtectionTone.Good),
            ProtectionState.ThreatFound => ("Ameaça", ProtectionTone.Danger),
            ProtectionState.Outdated => ("Antiga", ProtectionTone.Warning),
            ProtectionState.AntivirusOff => ("Desligado", ProtectionTone.Danger),
            ProtectionState.OtherAntivirus => ("Outro antivírus", ProtectionTone.Good),
            _ => ("Sem resposta", ProtectionTone.Neutral),
        };
        yield return new("\uEA18", "Vírus conhecidos",
            defender?.SignaturesUpdated is { } updated ? $"Lista do Defender atualizada {Day(updated)}" : "A lista de vírus do antivírus do Windows",
            virusBadge, virusTone, 0);

        var realTime = defender?.RealTimeEnabled;
        yield return new("\uE7B3", "O que você abre", "O antivírus confere cada arquivo na hora de abrir",
            antivirus == ProtectionState.OtherAntivirus ? "Outro antivírus" : realTime switch { true => "Ligado", false => "Desligado", null => "Sem resposta" },
            antivirus == ProtectionState.OtherAntivirus ? ProtectionTone.Good : realTime switch { true => ProtectionTone.Good, false => ProtectionTone.Danger, null => ProtectionTone.Neutral }, 1);

        var review = _service.Review;
        var doubts = Doubts();
        yield return Watched("\uE7E8", "O que abre com o Windows", review?.StartupCount, "programa abre sozinho", "programas abrem sozinhos",
            doubts.Count(e => e.Item.Startup is not null), 2);
        yield return Watched("\uE896", "Programas baixados", review?.NewDownloads, "programa novo em Downloads e Área de Trabalho", "programas novos em Downloads e Área de Trabalho",
            doubts.Count(e => e.Item.Startup is null), 3);
    }

    private WatchRow Watched(string glyph, string title, int? total, string one, string many, int doubts, int index)
    {
        var detail = total switch
        {
            null => IsReviewing ? "Olhando agora" : "Ainda não olhei",
            1 => $"1 {one}",
            _ => $"{total} {many}",
        };
        return total is null
            ? new(glyph, title, detail, IsReviewing ? "Olhando" : "Pausado", ProtectionTone.Neutral, index)
            : new(glyph, title, detail, doubts == 0 ? "Tudo certo" : $"{doubts} para revisar", doubts == 0 ? ProtectionTone.Good : ProtectionTone.Warning, index);
    }

    private IEnumerable<ProtectionHistoryRow> BuildHistory()
    {
        var events = _service.History.Select(e => (When: (DateTimeOffset?)e.When, Glyph: e.IsProblem ? "\uE7BA" : "\uE73E", e.Title, e.Detail, e.IsProblem));
        var detections = (_service.Detections ?? []).Select(d => (d.When, Glyph: "\uEA18",
            Title: d.FileName ?? d.ThreatName,
            Detail: $"{ThreatNames.Describe(d.ThreatName)}. {DescribeStatus(d.Status)}",
            IsProblem: d.Status == DetectionStatus.Pending));
        return events.Concat(detections)
            .OrderByDescending(e => e.When)
            .Take(MaxHistory)
            .Select((e, i) => new ProtectionHistoryRow(e.Glyph, e.Title, e.Detail, DayAndTime(e.When), e.IsProblem, i));
    }

    private static string DescribeStatus(DetectionStatus status) => status switch
    {
        DetectionStatus.Pending => "Ainda não foi resolvido.",
        DetectionStatus.Cleaned => "O Defender limpou.",
        DetectionStatus.Quarantined => "O Defender isolou.",
        DetectionStatus.Removed => "O Defender removeu.",
        DetectionStatus.Allowed => "Foi liberado no Defender.",
        DetectionStatus.Blocked => "O Defender barrou.",
        _ => "O Defender registrou.",
    };

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        // A situação é lida de tempos em tempos: sem mudança, a lista fica como está e não pisca.
        var items = source.ToList();
        if (target.SequenceEqual(items))
        {
            return;
        }

        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private static string DayAndTime(DateTimeOffset? date) => date is { } when ? $"{Day(when)}, {when.ToLocalTime():HH:mm}" : "sem data";

    private static string FolderOf(string? path) => path is null ? string.Empty : Path.GetDirectoryName(path) ?? path;

    private static string ShortName(string? path) => path is null ? string.Empty : Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path;
}
