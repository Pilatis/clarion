using System.Diagnostics;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Controls;
using Clarion.App.Services;
using Clarion.App.Services.Slowness;
using Clarion.Core.Processes;
using Clarion.Core.Slowness;

namespace Clarion.App.ViewModels;

/// <summary>
/// "Por que meu PC está lento?": mede por uns 10 segundos, diz o motivo e oferece o botão que
/// resolve. Depois de resolver algo por aqui, mede de novo para conferir se melhorou.
/// </summary>
public sealed partial class SlownessViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeSpan s_estimate = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan s_stepPause = TimeSpan.FromMilliseconds(220);

    /// <summary>Comparar com uma medição mais velha que isto não diz se o botão ajudou.</summary>
    private static readonly TimeSpan s_comparable = TimeSpan.FromMinutes(15);

    private readonly ISlownessProbe _probe;
    private readonly MemoryViewModel _memory;
    private readonly IProcessActions _actions;
    private readonly DialogService _dialogs;
    private readonly AppIconService _icons;
    private readonly TimeProvider _time;
    private readonly DispatcherTimer _countdown = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _elapsed = new();
    private CancellationTokenSource? _cancel;
    private SlownessReport? _report;
    private DateTimeOffset _measuredAt;

    public SlownessViewModel(
        ISlownessProbe probe, MemoryViewModel memory, IProcessActions actions, DialogService dialogs, AppIconService icons, TimeProvider time)
    {
        _probe = probe;
        _memory = memory;
        _actions = actions;
        _dialogs = dialogs;
        _icons = icons;
        _time = time;
        _countdown.Tick += (_, _) => RenderCountdown();
    }

    /// <summary>Um botão resolve em outra página: traz o comando do app.</summary>
    public event EventHandler<string>? CommandRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMeasuring), nameof(CardText), nameof(CardButton))]
    [NotifyCanExecuteChangedFor(nameof(MeasureCommand), nameof(StopCommand), nameof(ApplyCommand))]
    public partial SlownessState State { get; set; }

    public bool IsMeasuring => State == SlownessState.Measuring;

    // ---------- Medindo ----------

    public IReadOnlyList<ConnectionStep> Steps { get; } =
        [.. Enum.GetValues<SlownessArea>().Select((area, i) => new ConnectionStep(IconOf(area), SlownessText.AreaName(area), string.Empty, i))];

    [ObservableProperty]
    public partial double WorkPercent { get; set; }

    [ObservableProperty]
    public partial string RemainingText { get; set; } = string.Empty;

    // ---------- Resultado ----------

    [ObservableProperty]
    public partial MascotMood Mood { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardText))]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MeasuredText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ReasonCard? Main { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOthers))]
    public partial IReadOnlyList<ReasonCard> Others { get; set; } = [];

    public bool HasOthers => Others.Count > 0;

    [ObservableProperty]
    public partial IReadOnlyList<CheckTile> Checks { get; set; } = [];

    /// <summary>O que melhorou desde a medição anterior; vazio se nada mudou.</summary>
    [ObservableProperty]
    public partial string SolvedText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    [ObservableProperty]
    public partial ToastGlyph StatusGlyph { get; set; }

    // ---------- Cartão da tela inicial ----------

    public string CardText => State switch
    {
        SlownessState.Measuring => "Medindo agora. Leva uns 10 segundos.",
        SlownessState.Done => $"Às {_measuredAt.ToString("HH:mm", s_culture)}: {Headline}.",
        _ => "Meço processador, memória, disco, inicialização e internet, e digo o que está pesando.",
    };

    public string CardButton => State switch
    {
        SlownessState.Measuring => "Acompanhar",
        SlownessState.Done => "Medir de novo",
        _ => "Descobrir o motivo",
    };

    [RelayCommand(CanExecute = nameof(CanMeasure))]
    private async Task MeasureAsync()
    {
        var before = State;
        Begin();
        var token = _cancel!.Token;
        try
        {
            var reading = await _probe.MeasureAsync(new Progress<SlownessReading>(ShowProgress), token);
            foreach (var (step, area) in Steps.Zip(Enum.GetValues<SlownessArea>()))
            {
                step.Finish(SlownessText.Line(area, reading));
                await Task.Delay(s_stepPause, token);
            }

            var previous = _time.GetLocalNow() - _measuredAt < s_comparable ? _report : null;
            _measuredAt = _time.GetLocalNow();
            Render(SlownessDiagnosis.From(reading), previous);
            before = SlownessState.Done;
        }
        catch (OperationCanceledException)
        {
            // Cancelado: volta para o resultado anterior, se havia.
        }
        finally
        {
            _countdown.Stop();
            State = before;
        }
    }

    private bool CanMeasure() => !IsMeasuring;

    [RelayCommand(CanExecute = nameof(IsMeasuring))]
    private void Stop() => _cancel?.Cancel();

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    [RelayCommand(CanExecute = nameof(CanMeasure))]
    private async Task ApplyAsync(ReasonFix? fix)
    {
        switch (fix?.Fix)
        {
            case SlownessFix.FreeMemory when _memory.CleanNowCommand.CanExecute(null):
                await _memory.CleanNowCommand.ExecuteAsync(null);
                await CheckAgainAsync();
                break;
            case SlownessFix.LowerPriority when fix.Reason.Culprit is { } program:
                await ActAsync(
                    () => _actions.SetPriority(program.Name, ProgramPriority.BelowNormal).Affected > 0,
                    $"{program.DisplayName} agora cede a vez para os outros programas. Vale até ele fechar",
                    $"O Windows não deixou mudar a prioridade de {program.DisplayName}",
                    ToastGlyph.Done);
                break;
            case SlownessFix.EndProgram when fix.Reason.Culprit is { } program && ConfirmEnd(program):
                await ActAsync(
                    () => _actions.EndProgram(program.Name).Affected > 0,
                    $"{program.DisplayName} foi finalizado",
                    $"Não foi possível finalizar {program.DisplayName}",
                    ToastGlyph.Power);
                break;
            case SlownessFix.BalancedPower:
                await ActAsync(PowerPlan.UseBalanced, "O Windows está no plano Equilibrado", "O Windows não deixou trocar o plano de energia", ToastGlyph.Power);
                break;
            case { } other when CommandFor(other) is { } command:
                CommandRequested?.Invoke(this, command);
                break;
        }
    }

    public void Dispose()
    {
        _countdown.Stop();
        _cancel?.Cancel();
        _cancel?.Dispose();
    }

    private static string? CommandFor(SlownessFix fix) => fix switch
    {
        SlownessFix.SeeProcesses => "ir:processos",
        SlownessFix.CleanDisk => "limpeza-rapida",
        SlownessFix.FindLargeFiles => "arquivos-pesados",
        SlownessFix.ChooseStartup => "ir:inicializacao",
        SlownessFix.TestConnection => "testar-conexao",
        SlownessFix.RepairConnection => "reparar-internet",
        SlownessFix.SeeHardware => "ir:saude",
        _ => null,
    };

    private bool ConfirmEnd(ProgramLoad program) => _dialogs.Confirm(new ConfirmRequest(
        Title: $"Finalizar {program.DisplayName}?",
        Message: "O programa fecha na hora, sem salvar. Qualquer trabalho não salvo nele será perdido.",
        Details: [$"{program.Name}.exe"],
        Warnings: [],
        ConfirmText: "Finalizar"));

    private async Task ActAsync(Func<bool> act, string done, string refused, ToastGlyph glyph)
    {
        var worked = await Task.Run(act);
        StatusText = null;
        StatusIsError = !worked;
        StatusGlyph = worked ? glyph : ToastGlyph.Warning;
        StatusText = worked ? done : refused;
        if (worked)
        {
            await CheckAgainAsync();
        }
    }

    private Task CheckAgainAsync() => MeasureCommand.CanExecute(null) ? MeasureCommand.ExecuteAsync(null) : Task.CompletedTask;

    private void Begin()
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        foreach (var step in Steps)
        {
            step.Begin("Medindo");
        }

        _elapsed.Restart();
        State = SlownessState.Measuring;
        RenderCountdown();
        _countdown.Start();
    }

    /// <summary>Os números andam enquanto mede; a conclusão só vem no fim, com a média.</summary>
    private void ShowProgress(SlownessReading reading)
    {
        foreach (var (step, area) in Steps.Zip(Enum.GetValues<SlownessArea>()))
        {
            var measured = area switch
            {
                SlownessArea.Processor => reading.Processor is not null,
                SlownessArea.Memory => reading.Memory is not null,
                SlownessArea.Internet => reading.Internet is not null,
                _ => false,
            };
            if (IsMeasuring && measured && step.Tone == ProtectionTone.Busy)
            {
                step.Begin(SlownessText.Line(area, reading));
            }
        }
    }

    private void RenderCountdown()
    {
        var left = s_estimate - _elapsed.Elapsed;
        RemainingText = left.TotalSeconds >= 2 ? $"Faltam {Math.Ceiling(left.TotalSeconds):0} s" : "Quase lá";
        WorkPercent = Math.Min(97, 100 * _elapsed.Elapsed / s_estimate);
    }

    private void Render(SlownessReport report, SlownessReport? previous)
    {
        _report = report;
        var solved = report.SolvedSince(previous);
        SolvedText = string.Join(" · ", solved.Select(r => SlownessText.Solved(r, previous!.Reading, report.Reading)));
        Headline = SlownessText.Headline(report);
        Summary = SlownessText.Summary(report);
        Mood = report.Main switch
        {
            { IsStrong: true } => MascotMood.Worried,
            not null => MascotMood.Pointing,
            _ when report.IsEmpty => MascotMood.Worried,
            _ => solved.Count > 0 ? MascotMood.Celebrating : MascotMood.Happy,
        };
        MeasuredText = $"Medido às {_measuredAt.ToString("HH:mm", s_culture)}, durante 10 segundos";
        var cards = report.Reasons.Select((r, i) => Card(r, report.Reading, Math.Max(0, i - 1))).ToList();
        Main = cards.FirstOrDefault();
        Others = [.. cards.Skip(1)];
        Checks = [.. report.Checks.Select((c, i) => new CheckTile(
            IconOf(c.Area),
            SlownessText.AreaName(c.Area),
            SlownessText.Value(c.Area, report.Reading),
            SlownessText.Detail(c.Area, report.Reading),
            c.State switch
            {
                CheckState.Good => ProtectionTone.Good,
                CheckState.Attention => ProtectionTone.Warning,
                CheckState.Problem => ProtectionTone.Danger,
                _ => ProtectionTone.Neutral,
            },
            i))];
    }

    private ReasonCard Card(SlownessReason reason, SlownessReading reading, int index)
    {
        double Amount(ProgramLoad p) => reason.Area == SlownessArea.Processor ? p.CpuPercent : p.MemoryBytes;
        var most = reason.Programs.Select(Amount).DefaultIfEmpty().Max();
        var programs = reason.Programs.Select((p, i) => new LoadRow(
            p.DisplayName, _icons.GetIcon(p.Path), SlownessText.Load(reason, p), most <= 0 ? 0 : Amount(p) / most, i));
        return new ReasonCard(
            reason,
            reason.Kind == SlownessKind.PowerSaving ? LineIconKind.Power : IconOf(reason.Area),
            SlownessText.Title(reason, reading),
            SlownessText.Explain(reason, reading),
            reason.IsStrong ? ProtectionTone.Danger : ProtectionTone.Warning,
            [.. programs],
            index);
    }

    private static LineIconKind IconOf(SlownessArea area) => area switch
    {
        SlownessArea.Processor => LineIconKind.Chip,
        SlownessArea.Memory => LineIconKind.Memory,
        SlownessArea.Disk => LineIconKind.Disk,
        SlownessArea.Startup => LineIconKind.Rocket,
        _ => LineIconKind.Globe,
    };
}
