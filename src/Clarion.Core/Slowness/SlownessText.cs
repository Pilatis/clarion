using System.Globalization;
using Clarion.Core.Formatting;
using Clarion.Core.Hardware;
using Clarion.Core.Network;

namespace Clarion.Core.Slowness;

/// <summary>O diagnóstico em português, com os números que foram medidos.</summary>
public static class SlownessText
{
    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>A resposta em uma frase curta.</summary>
    public static string Headline(SlownessReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Main is { } main ? Title(main, report.Reading)
            : report.IsEmpty ? "Não consegui medir agora"
            : "Não achei nada deixando o PC lento agora";
    }

    public static string Summary(SlownessReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Main is { } main)
        {
            return Explain(main, report.Reading);
        }

        return report.IsEmpty ? "O Windows não respondeu às medições. Tente de novo em alguns segundos."
            : report.IsPartial ? "O que consegui medir está bem, mas faltou uma parte. Veja abaixo o que não deu para conferir."
            : "Processador, memória, disco, inicialização e internet estão com folga. Se travar de novo, clique em Medir de novo na mesma hora, porque eu olho o que está acontecendo naquele momento.";
    }

    public static string Title(SlownessReason reason, SlownessReading reading)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(reading);
        return reason.Kind switch
        {
            SlownessKind.ProcessorBusy or SlownessKind.DiskBusy when reason.Culprit is { } culprit && WindowsWork.Describe(culprit.Name) is { } work => work,
            SlownessKind.ProcessorBusy => reason.Culprit is { } culprit
                ? $"{culprit.DisplayName} está usando muito processador"
                : "Muitos programas estão dividindo o processador",
            SlownessKind.ProcessorHeld => "O processador está abaixo da velocidade normal",
            SlownessKind.PowerSaving => "A economia de energia está ligada",
            SlownessKind.MemoryFull => reason.IsStrong ? "A memória está quase cheia" : "A memória está alta",
            SlownessKind.DiskBusy => reason.Culprit is { } culprit ? $"{culprit.DisplayName} está ocupando o disco" : "O disco está ocupado demais",
            SlownessKind.DiskFull => $"O disco {reading.Disk?.Name} está quase cheio",
            SlownessKind.DiskFailing => $"O disco {reading.Disk?.Name} pode estar falhando",
            SlownessKind.DiskHot => $"O disco {reading.Disk?.Name} está quente demais",
            SlownessKind.DiskIsHard => "O Windows está num HD",
            SlownessKind.StartupHeavy => "Muita coisa abre junto com o Windows",
            SlownessKind.InternetDown => "O PC está sem internet",
            _ => "A internet está oscilando",
        };
    }

    public static string Explain(SlownessReason reason, SlownessReading reading)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(reading);
        return reason.Kind switch
        {
            SlownessKind.ProcessorBusy => ExplainProcessor(reason, reading),
            SlownessKind.ProcessorHeld =>
                $"Com bastante trabalho, ele está a {Whole(reading.Processor?.SpeedPercent)} da velocidade de fábrica. Costuma ser calor: veja se as saídas de ar estão livres e sem poeira.",
            SlownessKind.PowerSaving => reading.Processor?.Power == PowerLimit.BatterySaver
                ? "O Windows segura o processador para a bateria durar mais. Ligue o PC na tomada e ele volta ao normal."
                : "O plano de energia escolhido no Windows segura o processador. O plano Equilibrado devolve a velocidade.",
            SlownessKind.MemoryFull => ExplainMemory(reason, reading.Memory),
            SlownessKind.DiskBusy => ExplainDisk(reason, reading.Disk),
            SlownessKind.DiskFull =>
                $"Restam {Bytes(reading.Disk?.FreeBytes)} de {Bytes(reading.Disk?.TotalBytes)}. O Windows precisa de espaço livre para atualizar e guardar o que não cabe na memória.",
            SlownessKind.DiskFailing => reading.Disk?.Hardware is { } part ? HardwareText.Explain(part) : string.Empty,
            SlownessKind.DiskHot => $"{Heat(reading.Disk)}Para se proteger, ele trabalha mais devagar. Veja se a entrada de ar está livre.",
            SlownessKind.DiskIsHard =>
                $"Cada pedido levou {ConnectionText.Ms(reading.Disk?.ResponseMs ?? 0)}. Um SSD costuma responder em menos de 1 ms, e a troca é o que mais se sente num PC assim.",
            SlownessKind.StartupHeavy => ExplainStartup(reading.Startup),
            SlownessKind.InternetDown => "Sites, vídeos e jogos on-line param, mas o resto do PC não depende disso.",
            _ => $"{Ping(reading.Internet)} Se o que está lento são sites, vídeos ou jogos on-line, o motivo pode ser este.",
        };
    }

    /// <summary>O que melhorou desde a medição anterior, com os números das duas.</summary>
    public static string Solved(SlownessReason reason, SlownessReading before, SlownessReading after)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return reason.Kind switch
        {
            SlownessKind.ProcessorBusy => $"Processador de {Whole(before.Processor?.UsedPercent)} para {Whole(after.Processor?.UsedPercent)}",
            SlownessKind.ProcessorHeld => "O processador voltou à velocidade normal",
            SlownessKind.PowerSaving => "A economia de energia foi desligada",
            SlownessKind.MemoryFull => $"Memória de {Whole(before.Memory?.UsedPercent)} para {Whole(after.Memory?.UsedPercent)}",
            SlownessKind.DiskBusy => $"Disco ocupado de {Whole(before.Disk?.ActivePercent)} para {Whole(after.Disk?.ActivePercent)} do tempo",
            SlownessKind.DiskFull => $"Espaço livre de {Bytes(before.Disk?.FreeBytes)} para {Bytes(after.Disk?.FreeBytes)}",
            SlownessKind.DiskFailing => "O disco voltou a responder bem",
            SlownessKind.DiskHot => "O disco esfriou",
            SlownessKind.DiskIsHard => "O HD está com folga",
            SlownessKind.StartupHeavy => $"Programas que abrem com o Windows: de {before.Startup?.Enabled} para {after.Startup?.Enabled}",
            SlownessKind.InternetDown => "A internet voltou",
            _ => "A internet parou de oscilar",
        };
    }

    /// <summary>Quanto um programa pesa no motivo em que aparece.</summary>
    public static string Load(SlownessReason reason, ProgramLoad program)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(program);
        return reason.Area == SlownessArea.Processor ? Formatting.Percent.Format(program.CpuPercent) : ByteSize.Format(program.MemoryBytes);
    }

    public static string AreaName(SlownessArea area) => area switch
    {
        SlownessArea.Processor => "Processador",
        SlownessArea.Memory => "Memória",
        SlownessArea.Disk => "Disco",
        SlownessArea.Startup => "Inicialização",
        _ => "Internet",
    };

    /// <summary>O número principal de uma parte do PC.</summary>
    public static string Value(SlownessArea area, SlownessReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return area switch
        {
            SlownessArea.Processor when reading.Processor is { } p => Whole(p.UsedPercent),
            SlownessArea.Memory when reading.Memory is { } m => Whole(m.UsedPercent),
            SlownessArea.Disk when reading.Disk is { } d => d.ActivePercent is { } active ? Whole(active) : $"{ByteSize.Format(d.FreeBytes)} livres",
            SlownessArea.Startup when reading.Startup is { } s => s.Enabled == 1 ? "1 programa" : $"{s.Enabled} programas",
            SlownessArea.Internet when reading.Internet is { } i => i.IsDown ? "Sem internet" : i.PingMs is { } ping ? ConnectionText.Ms(ping) : "Funcionando",
            _ => "Não medido",
        };
    }

    /// <summary>O que o número quer dizer.</summary>
    public static string Detail(SlownessArea area, SlownessReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return area switch
        {
            SlownessArea.Processor when reading.Processor is not null => "de uso médio",
            SlownessArea.Memory when reading.Memory is { } m => $"{ByteSize.Format(m.UsedBytes)} de {ByteSize.Format(m.TotalBytes)}",
            SlownessArea.Disk when reading.Disk is { } d => d.ActivePercent is null
                ? "o Windows não informou a atividade"
                : $"do tempo ocupado · {ByteSize.Format(d.FreeBytes)} livres",
            SlownessArea.Startup when reading.Startup is { } s => s.BootTime is { } boot ? $"o Windows ligou em {Duration.Elapsed(boot)}" : "abrem com o Windows",
            SlownessArea.Internet when reading.Internet is { } i => i.IsDown ? "agora" : i.PingMs is null ? "esta rede não responde ao ping" : "de ping médio recente",
            _ => "o Windows não informou",
        };
    }

    /// <summary>O número e o que ele quer dizer, em uma linha.</summary>
    public static string Line(SlownessArea area, SlownessReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var continues = area switch
        {
            SlownessArea.Processor => reading.Processor is not null,
            SlownessArea.Disk => reading.Disk?.ActivePercent is not null,
            SlownessArea.Startup => reading.Startup is { BootTime: null },
            SlownessArea.Internet => reading.Internet is { IsDown: true } or { PingMs: not null },
            _ => false,
        };
        return $"{Value(area, reading)}{(continues ? " " : ", ")}{Detail(area, reading)}";
    }

    private static string ExplainProcessor(SlownessReason reason, SlownessReading reading)
    {
        var total = Whole(reading.Processor?.UsedPercent);
        if (reason.Culprit is not { } culprit)
        {
            return $"O uso médio foi de {total}, e nenhum programa responde sozinho por isso. Fechar o que você não está usando ajuda.";
        }

        var share = $"{Formatting.Percent.Format(culprit.CpuPercent)} do processador, de um total de {total} em uso.";
        return WindowsWork.Describe(culprit.Name) is not null ? $"Está usando {share} Termina sozinho, e o melhor é esperar."
            : !culprit.CanEnd ? $"{culprit.DisplayName} faz parte do sistema e está usando {share}"
            : string.Equals(culprit.Name, reading.Game, StringComparison.OrdinalIgnoreCase) ? $"Ele está usando {share} Para um jogo aberto, isso é esperado."
            : culprit.IsLowPriority ? $"Ele está usando {share} Já está com menos prioridade, então os outros programas passam na frente."
            : $"Ele está usando {share} Com menos prioridade, ele continua aberto e deixa os outros programas passarem na frente.";
    }

    private static string ExplainMemory(SlownessReason reason, MemoryReading? memory)
    {
        var start = $"{Bytes(memory?.UsedBytes)} de {Bytes(memory?.TotalBytes)} em uso.";
        return memory?.PagesPerSecond >= SlownessDiagnosis.PagingHeavy
            ? $"{start} O Windows já está usando o disco no lugar da memória, que é muito mais lento."
            : reason.IsStrong
                ? $"{start} Sem folga, trocar de programa demora mais."
                : $"{start} Ainda há folga, mas abrir mais programas pode travar.";
    }

    private static string ExplainDisk(SlownessReason reason, DriveReading? disk)
    {
        var busy = $"Ficou ocupado {Whole(disk?.ActivePercent)} do tempo";
        var response = disk?.ResponseMs is { } ms ? $" e cada pedido levou {ConnectionText.Ms(ms)}" : string.Empty;
        var ending = reason.Culprit is { } culprit && WindowsWork.Describe(culprit.Name) is not null
            ? "Termina sozinho, e o melhor é esperar."
            : reason.IsStrong ? "Tudo que precisa abrir ou salvar entra na fila." : "Ele ainda responde bem, mas está perto do limite.";
        return $"{busy}{response}. {ending}";
    }

    private static string Heat(DriveReading? disk) =>
        disk?.Hardware?.Reading?.TemperatureC is { } now ? $"Ele está em {HardwareText.Degrees(now)}. " : string.Empty;

    private static string ExplainStartup(StartupReading? startup)
    {
        if (startup is null)
        {
            return string.Empty;
        }

        var boot = startup.BootTime is { } time ? $"O Windows levou {Duration.Elapsed(time)} para ligar. " : string.Empty;
        var open = startup.Open > 1 ? $", e pelo menos {startup.Open} estão abertos agora, usando {ByteSize.Format(startup.MemoryBytes)} de memória" : string.Empty;
        return $"{boot}{startup.Enabled} programas abrem com ele{open}. Desligue os que você não usa todo dia.";
    }

    private static string Ping(InternetReading? internet) =>
        internet?.PingMs is { } ping ? $"Nas medições mais recentes, o ping médio foi de {ConnectionText.Ms(ping)}." : "Nas medições mais recentes, parte das respostas se perdeu ou demorou.";

    private static string Whole(double? percent) => percent is { } value ? value.ToString("0", s_culture) + "%" : "–";

    private static string Bytes(long? value) => value is { } bytes ? ByteSize.Format(bytes) : "–";
}
