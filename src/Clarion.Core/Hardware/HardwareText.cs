using System.Globalization;

namespace Clarion.Core.Hardware;

/// <summary>Os textos da Saúde do PC: nomes, números e explicações em português simples.</summary>
public static class HardwareText
{
    public const string Unknown = "Não informado";

    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    // ---------- Números ----------

    public static string Degrees(int celsius) => $"{celsius} °C";

    public static string Degrees(int? celsius) => celsius is { } value ? Degrees(value) : Unknown;

    public static string Percent(int? value) => value is { } v ? $"{v}%" : Unknown;

    public static string Hours(long? hours) => hours switch
    {
        null => Unknown,
        1 => "1 hora",
        { } h => h.ToString("N0", s_culture) + " horas",
    };

    /// <summary>Quantidade de algo ruim: zero vira "Nenhum", para não confundir com falta de leitura.</summary>
    public static string Count(long? value) => value switch
    {
        null => Unknown,
        0 => "Nenhum",
        { } v => v.ToString("N0", s_culture),
    };

    /// <summary>Tamanho como vem na caixa do disco (mil em mil): "240 GB", "1 TB", "1,92 TB".</summary>
    public static string DiskSize(ulong bytes)
    {
        const double gigabyte = 1e9;
        const double terabyte = 1e12;
        return bytes >= 0.9995 * terabyte
            ? (bytes / terabyte).ToString("0.##", s_culture) + " TB"
            : (bytes / gigabyte).ToString(bytes >= 10 * gigabyte ? "0" : "0.#", s_culture) + " GB";
    }

    /// <summary>Dados gravados, também de mil em mil, que é como o fabricante anuncia a durabilidade.</summary>
    public static string Written(ulong? bytes) => bytes switch
    {
        null => Unknown,
        >= 1_000_000_000_000 => (bytes.Value / 1e12).ToString("0.0", s_culture) + " TB",
        >= 1_000_000_000 => (bytes.Value / 1e9).ToString("0", s_culture) + " GB",
        _ => (bytes.Value / 1e6).ToString("0", s_culture) + " MB",
    };

    // ---------- Discos ----------

    /// <summary>"SSD 240 GB", "HD 1 TB".</summary>
    public static string Name(DiskIdentity disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        return $"{Kind(disk.Kind)} {DiskSize(disk.SizeBytes)}";
    }

    /// <summary>"SATA, disco C:".</summary>
    public static string Where(DiskIdentity disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        var bus = disk.Bus switch
        {
            DiskBus.Sata => "SATA, ",
            DiskBus.Nvme => "NVMe, ",
            DiskBus.Usb => "USB, ",
            _ => string.Empty,
        };
        var letters = disk.Letters.Count switch
        {
            0 => "sem letra no Windows",
            1 => $"disco {disk.Letters[0]}",
            _ => $"discos {string.Join(", ", disk.Letters.Take(disk.Letters.Count - 1))} e {disk.Letters[^1]}",
        };
        var text = bus + letters;
        return char.ToUpper(text[0], s_culture) + text[1..];
    }

    /// <summary>Para o começo de uma frase: "O SSD 240 GB (C:)".</summary>
    public static string Place(DiskIdentity disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        var name = disk.Kind == DiskKind.Unknown ? "disco " + DiskSize(disk.SizeBytes) : Name(disk);
        return $"O {name}" + (disk.Letters.Count > 0 ? $" ({string.Join(", ", disk.Letters)})" : string.Empty);
    }

    /// <summary>O selo do disco.</summary>
    public static string Badge(DiskStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return status.Verdict.Main switch
        {
            DiskIssue.PredictsFailure or DiskIssue.WindowsUnhealthy or DiskIssue.Unreliable or DiskIssue.SpareLow => "Pode falhar",
            DiskIssue.ReadOnly => "Só leitura",
            DiskIssue.BadSectors or DiskIssue.MediaErrors or DiskIssue.Reallocated => "Com erros",
            DiskIssue.WindowsWarning => "Em alerta",
            DiskIssue.Worn => "No fim da vida",
            DiskIssue.Hot => "Muito quente",
            _ => status.Verdict.State == PartState.Unknown ? "Sem leitura" : "Tudo certo",
        };
    }

    /// <summary>O que está acontecendo e o que fazer. Vazio quando está tudo certo.</summary>
    public static string Explain(DiskStatus status, bool brief = false)
    {
        ArgumentNullException.ThrowIfNull(status);
        var (what, action) = status.Verdict.Main switch
        {
            DiskIssue.PredictsFailure => ("O próprio disco avisa que pode parar.", "Copie o que é importante antes de qualquer outra coisa. O Clarion não conserta defeito físico."),
            DiskIssue.ReadOnly => ("O SSD parou de aceitar gravações para proteger o que está nele.", "Copie seus arquivos agora e troque o disco."),
            DiskIssue.Unreliable => ("O SSD teve erros internos e perdeu confiabilidade.", "Copie seus arquivos agora e planeje a troca."),
            DiskIssue.SpareLow => ("As reservas internas do SSD estão acabando.", "Copie seus arquivos agora e planeje a troca."),
            DiskIssue.WindowsUnhealthy => ("O Windows marcou este disco como com defeito.", "Copie o que é importante antes de qualquer outra coisa."),
            DiskIssue.BadSectors => ("Há partes do disco que não respondem direito.", "Mantenha uma cópia dos seus arquivos. Se o número subir, troque o disco."),
            DiskIssue.MediaErrors => ("O disco já não conseguiu ler alguns dados.", "Mantenha uma cópia dos seus arquivos. Se o número subir, troque o disco."),
            DiskIssue.Reallocated => ("O disco já trocou partes com defeito por reservas.", "Ele ainda funciona. Mantenha uma cópia dos seus arquivos e acompanhe o número."),
            DiskIssue.WindowsWarning => ("O Windows pôs este disco em alerta.", "Mantenha uma cópia dos seus arquivos."),
            DiskIssue.Worn => ("O desgaste previsto pelo fabricante está acabando.", "Ele ainda funciona. Planeje a troca e mantenha uma cópia."),
            DiskIssue.Hot => ("Quente assim, o disco fica mais lento para se proteger.", "Veja se a entrada de ar está livre."),
            _ => (NoReading(status), string.Empty),
        };
        return brief || action.Length == 0 ? what : $"{what} {action}";
    }

    private static string NoReading(DiskStatus status) => status switch
    {
        { Asleep: true, Reading: null } => "O HD está parado para economizar energia. Leio quando ele voltar a ser usado, para não gastar o motor à toa.",
        { Reading.HasData: true } => string.Empty,
        { Disk.IsExternal: true } => "O adaptador USB não repassa os dados do disco. Não é sinal de defeito.",
        { Disk.Windows: WindowsDiskHealth.Healthy } => "Este disco não informa os detalhes. O Windows diz que ele está bem.",
        _ => "Este disco não informa os dados de saúde. Não é sinal de defeito.",
    };

    // ---------- Processador ----------

    /// <summary>A linha embaixo do nome: até quanto é normal ou por que não há número.</summary>
    public static string Explain(ProcessorStatus processor)
    {
        ArgumentNullException.ThrowIfNull(processor);
        return processor.Heat switch
        {
            ProcessorHeatState.Reading => $"Normal até {Degrees(processor.Limit - 1)}",
            ProcessorHeatState.DriverMissing => "Falta o PawnIO, o driver gratuito que lê o sensor",
            ProcessorHeatState.DriverStopped => "O driver ainda não respondeu. Reinicie o PC para ele começar",
            ProcessorHeatState.NeedsAdministrator => "Abra o Clarion como administrador para ler o sensor",
            ProcessorHeatState.Unsupported => "O driver que lê o sensor precisa do Windows 10 1809 ou mais novo, de 64 bits",
            _ => "Este processador não informa a temperatura",
        };
    }

    private static string Kind(DiskKind kind) => kind switch
    {
        DiskKind.Hdd => "HD",
        DiskKind.Ssd => "SSD",
        _ => "Disco",
    };

    // ---------- O que o Windows registrou ----------

    /// <summary>"O último foi ontem, 22:14, no disco D:".</summary>
    public static string LastSignal(SystemSignal signal, DateTimeOffset now, IReadOnlyList<DiskStatus> disks)
    {
        ArgumentNullException.ThrowIfNull(signal);
        var place = signal.Disk is { } number && disks.FirstOrDefault(d => d.Disk.Number == number) is { Disk.Letters.Count: > 0 } status
            ? $", no disco {status.Disk.Letters[0]}"
            : string.Empty;
        var last = signal.Kind == SignalKind.BlueScreen ? "A última foi" : "O último foi";
        return $"{last} {When(signal.When, now)}{place}";
    }

    /// <summary>"hoje, 09:02", "ontem, 22:14", "08/12, 22:14".</summary>
    public static string When(DateTimeOffset at, DateTimeOffset now)
    {
        at = at.ToOffset(now.Offset);
        var day = (now.Date - at.Date).Days switch
        {
            0 => "hoje",
            1 => "ontem",
            _ => at.ToString("dd/MM", s_culture),
        };
        return $"{day}, {at.ToString("HH:mm", s_culture)}";
    }

    // ---------- Topo da página ----------

    /// <summary>O título e a explicação do cartão principal.</summary>
    public static (string Title, string Text) Summary(HardwareSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var worst = snapshot.WorstDisk;
        if (worst is { Verdict.State: PartState.Critical })
        {
            var title = worst.Disk.Letters.Count > 0 ? $"Copie seus arquivos do disco {worst.Disk.Letters[0]}" : $"Copie seus arquivos do {Name(worst.Disk)}";
            return (title, $"{Place(worst.Disk)} está avisando que pode parar de funcionar. Faça uma cópia hoje e planeje a troca.");
        }

        if (worst is { Verdict.State: PartState.Attention })
        {
            return ($"{Place(worst.Disk)} precisa de atenção", Explain(worst));
        }

        if (snapshot.Gpus.FirstOrDefault(g => g.State == PartState.Attention) is { } gpu)
        {
            return ("A placa de vídeo está quente demais", $"Ela está em {Degrees(gpu.TemperatureC)} e reduz a velocidade para se proteger. Veja se as ventoinhas giram e se a entrada de ar está livre.");
        }

        if (snapshot.Processor is { State: PartState.Attention } processor)
        {
            return ("O processador está quente demais", $"Ele está em {Degrees(processor.TemperatureC)} há mais de {ProcessorStatus.HotSustain.TotalMinutes:0} minutos e fica mais lento para se proteger. Veja se as ventoinhas giram e se a entrada de ar está livre.");
        }

        if (snapshot.Battery is { State: PartState.Attention } battery)
        {
            return ("A bateria já segura bem menos carga", $"Ela guarda {battery.HealthPercent}% do que guardava quando nova. O notebook funciona normal na tomada.");
        }

        if (snapshot.Signals.Count(SignalKind.DiskError, SignalKind.ProcessorError, SignalKind.MemoryError) > 0)
        {
            return ("O Windows registrou erros de peça", "As peças respondem bem agora, mas houve falhas nos últimos 30 dias. Veja abaixo quais foram.");
        }

        if (snapshot.State == PartState.Unknown)
        {
            return ("As peças não informaram a saúde", "Isso é comum em máquina virtual e em alguns discos. Não é sinal de defeito.");
        }

        var silent = snapshot.Disks.Count(d => d is { Asleep: false, Verdict.State: PartState.Unknown }) switch
        {
            0 => string.Empty,
            1 => " Um disco não informa a saúde.",
            var n => $" {n} discos não informam a saúde.",
        };
        return ("Suas peças estão bem", $"Conferi {Checked(snapshot)}.{silent} Se algo mudar, eu aviso.");
    }

    private static string Checked(HardwareSnapshot snapshot)
    {
        var parts = new List<string>();
        var disks = snapshot.Disks.Count(d => d.Verdict.State != PartState.Unknown);
        if (disks > 0)
        {
            parts.Add(disks == 1 ? "o disco" : $"{disks} discos");
        }

        if (snapshot.Processor?.TemperatureC is not null)
        {
            parts.Add("o processador");
        }

        if (snapshot.Gpus.Any(g => g.TemperatureC is not null))
        {
            parts.Add("a placa de vídeo");
        }

        if (snapshot.Battery is not null)
        {
            parts.Add("a bateria");
        }

        if (snapshot.Signals.IsAvailable)
        {
            parts.Add("o que o Windows registrou");
        }

        return List(parts);
    }

    /// <summary>"a", "a e b", "a, b e c".</summary>
    public static string List(IReadOnlyList<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Count switch
        {
            0 => string.Empty,
            1 => items[0],
            _ => $"{string.Join(", ", items.Take(items.Count - 1))} e {items[^1]}",
        };
    }
}
