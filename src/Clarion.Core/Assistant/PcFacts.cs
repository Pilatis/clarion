using System.Globalization;
using Clarion.Core.Formatting;
using Clarion.Core.Hardware;
using Clarion.Core.Specs;

namespace Clarion.Core.Assistant;

/// <summary>
/// Transforma a ficha do PC nos pedaços que entram nas respostas, como <c>{processador}</c>. Só entra o
/// que foi lido de verdade: um dado que falta simplesmente não existe na lista.
/// </summary>
internal static class PcFacts
{
    private const int ListSize = 5;
    private const ulong Gigabyte = 1UL << 30;

    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Todos os nomes que um texto pode usar. Um teste confere a base contra esta lista.</summary>
    public static readonly IReadOnlySet<string> Names = new HashSet<string>(StringComparer.Ordinal)
    {
        "hora", "data", "indice", "memoria", "memoria_avaliacao", "livre", "total", "disco_avaliacao", "lixo",
        "computador", "processador", "processador_detalhe", "ram", "ram_detalhe", "ram_encaixes", "ram_avaliacao", "video", "video_driver",
        "placa_mae", "bios", "monitor", "windows", "windows11", "pecas",
        "discos", "disco_saude", "disco_tipo", "temperaturas", "temperatura_avaliacao", "bateria", "sinais",
        "apps_memoria", "apps_processador", "abre_com_windows", "programas", "programas_maiores", "protecao", "conexao",
    };

    public static IReadOnlyDictionary<string, string> From(ChatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var facts = new Dictionary<string, string>(StringComparer.Ordinal);
        AddNow(facts, context);
        if (context.Pc.Specs is { } specs)
        {
            AddSpecs(facts, specs, context);
        }

        if (context.Pc.Hardware is { HasData: true } hardware)
        {
            AddHardware(facts, hardware, context.Now);
        }

        AddPrograms(facts, context.Pc);
        Add(facts, "protecao", context.Pc.Pages.Protection);
        Add(facts, "conexao", context.Pc.Pages.Connection);
        return facts;
    }

    private static void AddNow(Dictionary<string, string> facts, ChatContext context)
    {
        facts["hora"] = context.Now.ToString("HH:mm", s_culture);
        facts["data"] = context.Now.ToString("dddd, d 'de' MMMM 'de' yyyy", s_culture);
        Add(facts, "indice", context.HealthScore?.ToString(s_culture));
        if (context.MemoryPercent > 0)
        {
            facts["memoria"] = $"{context.MemoryPercent:0}%";
            facts["memoria_avaliacao"] = context.IsMemoryHigh ? "Está bem cheia, vale liberar."
                : context.MemoryPercent >= 60 ? "Dá para dar uma aliviada."
                : "Está tranquila, mas posso otimizar mesmo assim.";
        }

        if (context.DiskFreeBytes is { } free)
        {
            facts["livre"] = ByteSize.Format(free);
        }

        if (context.DiskTotalBytes is > 0 and { } total)
        {
            facts["total"] = ByteSize.Format(total);
            facts["disco_avaliacao"] = context.IsDiskLow
                ? "É pouco: com menos de 10% livre, o Windows fica lento e as atualizações falham."
                : "Está com uma folga boa.";
        }

        if (context.ReclaimableBytes is > 0 and { } reclaimable)
        {
            facts["lixo"] = ByteSize.Format(reclaimable);
        }
    }

    private static void AddSpecs(Dictionary<string, string> facts, PcSpecs specs, ChatContext context)
    {
        if (specs.Processor is { } processor)
        {
            facts["processador"] = SpecText.Processor(processor.Name);
            Add(facts, "processador_detalhe", Join(
                processor.Cores is > 0 and { } cores ? SpecText.Count(cores, "núcleo", "núcleos") : null,
                processor.Threads is > 0 and { } threads ? SpecText.Count(threads, "thread", "threads") : null,
                SpecText.Gigahertz(processor.BaseMegahertz)));
        }

        AddMemory(facts, specs.Memory, context);
        var graphics = specs.Graphics.Select(g => g.Name + (g.MemoryBytes is >= Gigabyte and { } bytes ? $" ({SpecText.Memory(bytes)})" : string.Empty)).ToList();
        Add(facts, "video", HardwareText.List(graphics));
        Add(facts, "video_driver", specs.Graphics.Select(g => SpecText.Day(g.DriverDate)).FirstOrDefault(d => d is not null));
        if (specs.Board is { } board)
        {
            Add(facts, "computador", Words(SpecText.Maker(board.ComputerMaker), SpecText.Clean(board.ComputerModel)));
            Add(facts, "placa_mae", Words(SpecText.Maker(board.Maker), SpecText.Clean(board.Product)));
            Add(facts, "bios", Join(SpecText.Clean(board.BiosVersion), SpecText.Day(board.BiosDate) is { } day ? $"de {day}" : null));
        }

        Add(facts, "monitor", HardwareText.List([.. specs.Monitors.Select(Screen)]));
        if (specs.Windows is { Edition: { } edition } windows)
        {
            facts["windows"] = Join(Words(edition, windows.Release), windows.Architecture, windows.Build is { } build ? $"compilação {build}" : null) ?? edition;
        }

        Add(facts, "windows11", Windows11(specs, context));
        Add(facts, "pecas", Bullets(
        [
            Line("Computador", facts.GetValueOrDefault("computador")),
            Line("Processador", facts.GetValueOrDefault("processador")),
            Line("Memória", facts.GetValueOrDefault("ram")),
            Line("Vídeo", facts.GetValueOrDefault("video")),
            Line("Placa-mãe", facts.GetValueOrDefault("placa_mae")),
            Line("Windows", facts.GetValueOrDefault("windows")),
        ]));
    }

    private static void AddMemory(Dictionary<string, string> facts, MemorySpec? memory, ChatContext context)
    {
        if (memory is null)
        {
            return;
        }

        var bytes = memory.InstalledBytes > 0 ? memory.InstalledBytes : memory.UsableBytes ?? 0;
        if (bytes == 0)
        {
            return;
        }

        var type = memory.Modules.Select(m => SpecText.MemoryType(m.TypeCode)).FirstOrDefault(t => t is not null);
        facts["ram"] = Words(SpecText.Memory(bytes), type)!;
        var speed = memory.Modules.Select(m => m.Speed).FirstOrDefault(s => s is > 0);
        Add(facts, "ram_detalhe", Join(
            memory.Modules.Count > 0 ? SpecText.Count(memory.Modules.Count, "pente", "pentes") : null,
            speed is null ? null : $"{speed} MT/s"));
        Add(facts, "ram_encaixes", SpecBuilder.FreeSlots(memory) switch
        {
            null => null,
            0 => "Não há encaixe livre: para aumentar, é preciso trocar os pentes que já estão lá.",
            1 => "Há 1 encaixe livre para colocar mais.",
            { } free => $"Há {free} encaixes livres para colocar mais.",
        });
        var gigabytes = bytes / (double)Gigabyte;
        facts["ram_avaliacao"] = gigabytes switch
        {
            < 7 => "É pouco para hoje. Aumentar é a melhoria que mais aparece no dia a dia.",
            < 15 => context.IsMemoryHigh ? "Ela está cheia agora, então aumentar para 16 GB ajudaria bastante." : "Dá para o básico. Para jogos ou muitas abas, 16 GB fica mais confortável.",
            < 31 => context.IsMemoryHigh ? "É uma boa quantidade, mas está cheia agora. Vale ver qual programa está pesando antes de comprar mais." : "É uma boa quantidade. Só compensa aumentar para edição de vídeo, programas pesados ou jogos mais novos.",
            _ => "É bastante. Mais que isso não deve mudar nada no dia a dia.",
        };
    }

    /// <summary>
    /// Os requisitos que dá para conferir aqui. O modelo do processador fica com a ferramenta da Microsoft:
    /// a lista de aceitos muda.
    /// </summary>
    private static string? Windows11(PcSpecs specs, ChatContext context)
    {
        if (specs.Windows is not { } windows)
        {
            return null;
        }

        if (windows.Edition?.Contains("Windows 11", StringComparison.Ordinal) == true)
        {
            return "Este PC já está com o Windows 11.";
        }

        var missing = new List<string>();
        if (windows.Tpm is { } tpm && !tpm.Contains("2.0", StringComparison.Ordinal))
        {
            missing.Add("TPM 2.0 (às vezes ele existe e está desligado na BIOS)");
        }

        if (windows.Uefi == false)
        {
            missing.Add("inicialização UEFI");
        }

        if (specs.Memory?.InstalledBytes is > 0 and < 4 * Gigabyte)
        {
            missing.Add("4 GB de memória");
        }

        if (context.DiskTotalBytes is > 0 and < 64_000_000_000)
        {
            missing.Add("64 GB de disco");
        }

        if (missing.Count == 0 && windows.Tpm is null)
        {
            return "O resto atende, mas não consegui ler se este PC tem TPM 2.0. O app Verificação de Integridade do PC, da Microsoft, confere isso e o processador.";
        }

        return missing.Count == 0
            ? "Do que eu consigo conferir, este PC atende: TPM 2.0, UEFI, memória e disco. Falta só confirmar o modelo do processador no app Verificação de Integridade do PC, da Microsoft."
            : $"Pelo que eu li, este PC ainda não atende. Falta: {HardwareText.List(missing)}.";
    }

    private static void AddHardware(Dictionary<string, string> facts, HardwareSnapshot hardware, DateTime now)
    {
        Add(facts, "discos", Bullets(hardware.Disks.Select(DiskLine)));
        Add(facts, "disco_tipo", hardware.Disks.FirstOrDefault(d => d.Disk.Letters.Any(l => l.StartsWith('C')))?.Disk.Kind switch
        {
            DiskKind.Ssd => "O Windows deste PC já está em um SSD.",
            DiskKind.Hdd => "O Windows deste PC está em um HD. Trocar por um SSD é a melhoria que mais aparece.",
            _ => null,
        });
        Add(facts, "disco_saude", hardware.DiskState switch
        {
            PartState.Good => "Nenhum disco dá sinal de defeito.",
            PartState.Attention or PartState.Critical => $"{HardwareText.Place(hardware.WorstDisk!.Disk)}: {HardwareText.Explain(hardware.WorstDisk)}",
            _ => null,
        });

        var heat = new List<string?> { Line("Processador", Degrees(hardware.Processor?.TemperatureC)) };
        heat.AddRange(hardware.Gpus.Select(g => Line("Placa de vídeo", Degrees(g.TemperatureC))));
        heat.AddRange(hardware.Disks.Select(d => Line(HardwareText.Name(d.Disk), Degrees(d.Reading?.TemperatureC))));
        Add(facts, "temperaturas", Bullets(heat));
        if (facts.ContainsKey("temperaturas"))
        {
            var isHot = hardware.Processor?.IsHot == true || hardware.Gpus.Any(g => g.State == PartState.Attention)
                || hardware.Disks.Any(d => d.Verdict.Issues.Contains(DiskIssue.Hot));
            facts["temperatura_avaliacao"] = isHot ? "Tem peça quente demais agora." : "Está tudo dentro do normal.";
        }

        if (hardware.Battery is { HealthPercent: { } health } battery)
        {
            facts["bateria"] = $"Sua bateria ainda guarda {health}% do que guardava quando nova"
                + (battery.ChargePercent is { } charge ? $", e está com {charge}% de carga agora." : ".")
                + (battery.State == PartState.Attention ? " Já está gasta, vale planejar a troca." : string.Empty);
        }

        AddSignals(facts, hardware, new DateTimeOffset(now));
    }

    private static void AddSignals(Dictionary<string, string> facts, HardwareSnapshot hardware, DateTimeOffset now)
    {
        if (!hardware.Signals.IsAvailable)
        {
            return;
        }

        var found = new List<string?>
        {
            Signal(SignalKind.BlueScreen, "Tela azul", "Telas azuis"),
            Signal(SignalKind.UnexpectedShutdown, "Desligamento inesperado", "Desligamentos inesperados"),
            Signal(SignalKind.DiskError, "Erro de disco", "Erros de disco"),
            Signal(SignalKind.MemoryError, "Erro de memória", "Erros de memória"),
            Signal(SignalKind.ProcessorError, "Erro do processador", "Erros do processador"),
        };
        facts["sinais"] = Bullets(found) is { } list
            ? $"Nos últimos {SystemSignals.Days} dias, o Windows anotou:\n{list}"
            : $"Nos últimos {SystemSignals.Days} dias, o Windows não anotou tela azul, desligamento inesperado nem erro de peça.";

        string? Signal(SignalKind kind, string one, string many) => hardware.Signals.Count(kind) is > 0 and var count
            ? $"{(count == 1 ? one : many)}: {count}. {HardwareText.LastSignal(hardware.Signals.Last(kind)!, now, hardware.Disks)}"
            : null;
    }

    private static void AddPrograms(Dictionary<string, string> facts, PcReading pc)
    {
        Add(facts, "apps_memoria", Bullets(pc.OpenApps.OrderByDescending(a => a.MemoryBytes).Take(ListSize).Select(a => Line(a.Name, ByteSize.Format(a.MemoryBytes)))));
        Add(facts, "apps_processador", Bullets(pc.OpenApps.Where(a => a.CpuPercent >= 0.1).OrderByDescending(a => a.CpuPercent).Take(ListSize)
            .Select(a => Line(a.Name, a.CpuPercent.ToString("0.#", s_culture) + "%"))));
        if (pc.Startup is { } startup)
        {
            var names = startup.Where(e => e.IsEnabled).Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
            facts["abre_com_windows"] = names.Count switch
            {
                0 => "Nenhum programa está marcado para abrir junto com o Windows.",
                1 => $"Só 1 programa abre junto com o Windows: {names[0]}.",
                _ => $"{names.Count} programas abrem junto com o Windows:\n{Bullets(names.Take(ListSize + 1))}" + (names.Count > ListSize + 1 ? $"\n• e mais {names.Count - ListSize - 1}" : string.Empty),
            };
        }

        if (pc.Programs is { Count: > 0 } programs)
        {
            facts["programas"] = SpecText.Count(programs.Count, "programa instalado", "programas instalados");
            Add(facts, "programas_maiores", Bullets(programs.Where(p => p.SizeBytes is > 0).OrderByDescending(p => p.SizeBytes).Take(ListSize)
                .Select(p => Line(p.Name, ByteSize.Format(p.SizeBytes!.Value)))));
        }
    }

    private static string DiskLine(DiskStatus status)
    {
        var details = Join(
            HardwareText.Badge(status).ToLower(s_culture),
            status.Reading?.LifePercent is { } life ? $"{life}% de vida" : null,
            Degrees(status.Reading?.TemperatureC));
        var letters = status.Disk.Letters.Count > 0 ? $" ({string.Join(", ", status.Disk.Letters)})" : string.Empty;
        return $"{HardwareText.Name(status.Disk)}{letters}: {details}";
    }

    private static string Screen(MonitorSpec monitor)
    {
        var details = Join(
            monitor is { Width: { } width, Height: { } height } ? $"{width} x {height}" : null,
            monitor.Hertz is { } hertz ? $"{hertz} Hz" : null);
        return details is null ? monitor.Name : $"{monitor.Name} ({details})";
    }

    private static string? Degrees(int? celsius) => celsius is { } value ? HardwareText.Degrees(value) : null;

    private static string? Line(string label, string? value) => value is null ? null : $"{label}: {value}";

    private static string? Bullets(IEnumerable<string?> lines)
    {
        var text = string.Join('\n', lines.Where(l => !string.IsNullOrEmpty(l)).Select(l => "• " + l));
        return text.Length == 0 ? null : text;
    }

    private static string? Join(params string?[] parts) => Combine(", ", parts);

    private static string? Words(params string?[] parts) => Combine(" ", parts);

    private static string? Combine(string separator, string?[] parts)
    {
        var text = string.Join(separator, parts.Where(p => !string.IsNullOrEmpty(p)));
        return text.Length == 0 ? null : text;
    }

    private static void Add(Dictionary<string, string> facts, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            facts[name] = value;
        }
    }
}
