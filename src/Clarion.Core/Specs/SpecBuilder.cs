using Clarion.Core.Hardware;

namespace Clarion.Core.Specs;

/// <summary>Monta a lista de peças da aba Configuração e da ficha técnica: o que são e como estão.</summary>
public static class SpecBuilder
{
    private const string NoProblem = "Nenhum problema registrado";
    private const string Works = "Funcionando";

    /// <summary>Código do Gerenciador de Dispositivos para "a pessoa desativou".</summary>
    private const int Disabled = 22;

    public static IReadOnlyList<SpecPart> Build(PcSpecs specs, HardwareSnapshot health)
    {
        ArgumentNullException.ThrowIfNull(specs);
        ArgumentNullException.ThrowIfNull(health);
        var parts = new List<SpecPart>();
        if (specs.Processor is { } processor)
        {
            parts.Add(Processor(processor, health));
        }

        if (specs.Memory is { Modules.Count: > 0 } or { UsableBytes: > 0 })
        {
            parts.Add(Memory(specs.Memory, health.Signals));
        }

        parts.AddRange(specs.Graphics.Select((g, i) => Graphics(g, i, specs.Graphics.Count, health)));
        parts.AddRange(health.Disks.Select(Disk));
        if (specs.Board is { } board)
        {
            parts.Add(Board(board, health.Signals));
        }

        if (specs.Windows is { } windows)
        {
            parts.Add(Windows(windows, health.Signals));
        }

        if (specs.Monitors.Count > 0)
        {
            parts.Add(Monitors(specs.Monitors));
        }

        if (specs.Networks.Count > 0)
        {
            parts.Add(Network(specs.Networks));
        }

        if (specs.Sounds.Count > 0)
        {
            parts.Add(Sound(specs.Sounds));
        }

        if (specs.Windows is { } security)
        {
            parts.Add(Security(security));
        }

        if (health.Battery is { } battery)
        {
            parts.Add(Battery(battery));
        }

        return parts;
    }

    private static SpecPart Processor(ProcessorSpec p, HardwareSnapshot health)
    {
        var now = health.Processor;
        var heat = now?.TemperatureC is { } celsius ? HardwareText.Degrees(celsius) : null;
        var (state, title, detail) = FromSignals(health.Signals, SignalKind.ProcessorError);
        if (state != PartState.Attention && now is { State: PartState.Attention })
        {
            (state, title, detail) = (PartState.Attention, "Quente demais", $"Está em {HardwareText.Degrees(now.TemperatureC)} e fica mais lento para se proteger");
        }

        return new SpecPart(SpecKind.Processor, "cpu", "Processador", SpecText.Processor(p.Name),
            Join(Count(p.Cores, "núcleo", "núcleos"), Count(p.Threads, "thread", "threads")), state, title, detail,
            [
                new("Fabricante", Blank(SpecText.Maker(p.Maker))),
                new("Núcleos e threads", p is { Cores: { } cores, Threads: { } threads } ? $"{cores} e {threads}" : null),
                new("Velocidade base", SpecText.Gigahertz(p.BaseMegahertz)),
                new("Cache L2", SpecText.Cache(p.L2Kilobytes)),
                new("Cache L3", SpecText.Cache(p.L3Kilobytes)),
                new("Soquete", SpecText.Clean(p.Socket)),
                new("Virtualização", SpecText.OnOff(p.Virtualization)),
                new("Temperatura", heat, IsHealth: true),
            ])
        {
            Now = heat,
        };
    }

    private static SpecPart Memory(MemorySpec m, SystemSignals signals)
    {
        var (state, title, detail) = FromSignals(signals, SignalKind.MemoryError);
        var total = m.Modules.Count > 0 ? m.InstalledBytes : m.UsableBytes ?? 0;
        var type = m.Modules.Select(x => SpecText.MemoryType(x.TypeCode)).FirstOrDefault(t => t is not null);
        var speed = m.Modules.Select(x => x.Speed).Where(s => s is > 0).Min();
        var free = FreeSlots(m);
        var rows = new List<SpecRow>
        {
            new("Instalada", SpecText.Memory(total)),
            new("Disponível para o Windows", m.UsableBytes is { } usable ? SpecText.Memory(usable) : null),
            new("Tipo", type),
            new("Velocidade em uso", speed is { } s ? $"{s} MT/s" : null),
            new("Encaixes", m.Slots is { } slots ? free is { } f ? $"{slots}, {(f == 0 ? "nenhum livre" : SpecText.Count(f, "livre", "livres"))}" : $"{slots}" : null),
        };
        for (var i = 0; i < m.Modules.Count; i++)
        {
            var module = m.Modules[i];
            var label = $"Pente {i + 1}";
            rows.Add(new(label, Join(SpecText.Memory(module.Bytes), Blank(SpecText.Maker(module.Maker)), SpecText.Clean(module.PartNumber),
                module is { RatedSpeed: { } rated, Speed: { } used } && rated > used ? $"aceita {rated} MT/s" : null)));
            if (SpecText.Clean(module.Serial) is { } serial)
            {
                rows.Add(new($"{label}, número de série", serial, SpecPrivacy.Serial));
            }
        }

        return new SpecPart(SpecKind.Memory, "ram", "Memória", $"{SpecText.Memory(total)}{(type is null ? string.Empty : " " + type)}",
            Join(SpecText.Count(m.Modules.Count, "pente", "pentes"), free is { } n && n > 0 ? SpecText.Count(n, "encaixe livre", "encaixes livres") : null),
            state, title, detail, rows);
    }

    /// <summary>
    /// Encaixes livres. Memória soldada às vezes aparece com mais pentes do que encaixes; aí não dá para dizer.
    /// </summary>
    public static int? FreeSlots(MemorySpec memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        return memory.Slots is { } slots && slots >= memory.Modules.Count && memory.Modules.Count > 0 ? slots - memory.Modules.Count : null;
    }

    private static SpecPart Graphics(GraphicsSpec g, int index, int count, HardwareSnapshot health)
    {
        // Duas placas iguais no mesmo PC: sem como saber qual é qual, melhor não atribuir a temperatura.
        var matches = health.Gpus.Where(x => x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        var now = matches.Count == 1 ? matches[0] : null;
        var (state, title, detail) = IsBroken(g.ProblemCode) ? Problem(g.ProblemCode)
            : g.ProblemCode == Disabled ? (PartState.Unknown, "Desativada", "Está desligada no Windows, no Gerenciador de Dispositivos")
            : now is { State: PartState.Attention } ? (PartState.Attention, "Quente demais", $"Está em {HardwareText.Degrees(now.TemperatureC)} e reduz a velocidade para se proteger")
            : now is { TemperatureC: { } t } ? (PartState.Good, "Tudo certo", $"Está em {HardwareText.Degrees(t)}. Fica quente a partir de {HardwareText.Degrees(now.Limit)}")
            : (PartState.Good, Works, "O Windows não registra problema nela");
        return new SpecPart(SpecKind.Graphics, $"gpu:{index}", count > 1 ? $"Placa de vídeo {index + 1}" : "Placa de vídeo", g.Name,
            Join(g.MemoryBytes is { } vram ? SpecText.Memory(vram) + " de vídeo" : null, now?.TemperatureC is { } c ? HardwareText.Degrees(c) : null), state, title, detail,
            [
                new("Memória de vídeo", g.MemoryBytes is { } bytes ? SpecText.Memory(bytes) : null),
                new("Temperatura", now?.TemperatureC is { } heat ? HardwareText.Degrees(heat) : null, IsHealth: true),
                new("Ventoinha", now?.FanRpm is > 0 ? $"{now.FanRpm:0} rpm" : null, IsHealth: true),
                new("Versão do driver", SpecText.Clean(g.DriverVersion)),
                new("Data do driver", SpecText.Day(g.DriverDate)),
            ]);
    }

    private static SpecPart Disk(DiskStatus status)
    {
        var (disk, reading) = (status.Disk, status.Reading);
        var hdd = disk.Kind == DiskKind.Hdd;
        var explain = HardwareText.Explain(status);
        var rows = new List<SpecRow>
        {
            new("Modelo", SpecText.Clean(disk.Name)),
            new("Tipo", (disk.Kind, disk.Bus) switch
            {
                (DiskKind.Unknown, _) => null,
                (_, DiskBus.Nvme) => "SSD NVMe",
                (DiskKind.Ssd, DiskBus.Sata) => "SSD SATA",
                (DiskKind.Hdd, DiskBus.Sata) => "HD SATA",
                (DiskKind.Ssd, DiskBus.Usb) => "SSD externo",
                (DiskKind.Hdd, DiskBus.Usb) => "HD externo",
                (DiskKind.Ssd, _) => "SSD",
                _ => "HD",
            }),
            new("Capacidade", HardwareText.DiskSize(disk.SizeBytes)),
            new("No Windows", disk.Letters.Count > 0 ? HardwareText.List(disk.Letters) : "Sem letra"),
        };
        if (!hdd)
        {
            rows.Add(new("Vida restante", reading?.LifePercent is { } life ? $"{life}%" : null, IsHealth: true));
        }

        rows.Add(new("Temperatura", reading?.TemperatureC is { } heat && !status.Asleep ? HardwareText.Degrees(heat) : null, IsHealth: true));
        rows.Add(new("Tempo ligado", reading?.PowerOnHours is { } hours ? HardwareText.Hours(hours) : null, IsHealth: true));
        if (hdd)
        {
            rows.Add(new("Setores trocados", reading?.ReallocatedSectors is { } moved ? HardwareText.Count(moved) : null, IsHealth: true));
            rows.Add(new("Setores com defeito", reading?.PendingSectors is { } pending ? HardwareText.Count(pending) : null, IsHealth: true));
        }
        else
        {
            rows.Add(new("Dados gravados", reading?.WrittenBytes is { } written ? HardwareText.Written(written) : null, IsHealth: true));
            rows.Add(new("Erros de leitura", reading?.MediaErrors is { } errors ? HardwareText.Count(errors) : null, IsHealth: true));
        }

        rows.Add(new("Versão interna", SpecText.Clean(disk.Firmware)));
        if (SpecText.Clean(disk.Serial) is { } serial)
        {
            rows.Add(new("Número de série", serial, SpecPrivacy.Serial));
        }

        return new SpecPart(SpecKind.Disk, $"disk:{disk.Number}", disk.IsExternal ? "Disco externo" : "Disco", HardwareText.Name(disk),
            Join(reading?.LifePercent is { } l ? $"{l}% de vida" : reading?.TemperatureC is { } t && !status.Asleep ? HardwareText.Degrees(t) : null, disk.Letters.Count > 0 ? HardwareText.List(disk.Letters) : null),
            status.Verdict.State, HardwareText.Badge(status), explain.Length > 0 ? explain : "Nenhum sinal de defeito", rows);
    }

    private static SpecPart Board(BoardSpec b, SystemSignals signals)
    {
        var (state, title, detail) = FromSignals(signals, SignalKind.BoardError);
        var maker = SpecText.Maker(b.Maker);
        var product = SpecText.Clean(b.Product);
        var computer = Join(' ', Blank(SpecText.Maker(b.ComputerMaker)), SpecText.Clean(b.ComputerModel));
        var rows = new List<SpecRow>
        {
            new("Fabricante", Blank(maker)),
            new("Modelo", product),
            new("Computador", Blank(computer)),
            new("BIOS", Blank(Join(SpecText.Clean(b.BiosMaker), SpecText.Clean(b.BiosVersion)))),
            new("Data do BIOS", SpecText.Day(b.BiosDate)),
        };
        AddSerial(rows, "Número de série da placa", b.Serial);
        AddSerial(rows, "Número de série do PC", b.ComputerSerial);
        var name = Join(' ', Blank(maker), product);
        return new SpecPart(SpecKind.Board, "board", "Placa-mãe", name.Length > 0 ? name : "Placa-mãe",
            b.BiosDate is { } date ? $"BIOS de {date:MM/yyyy}" : name, state, title, detail, rows);
    }

    private static SpecPart Windows(WindowsSpec w, SystemSignals signals)
    {
        var crashes = signals.Count(SignalKind.BlueScreen);
        var cuts = signals.Count(SignalKind.UnexpectedShutdown);
        var (state, title, detail) = !signals.IsAvailable ? (PartState.Unknown, "Sem leitura", "O registro do Windows não respondeu")
            : crashes > 0 ? (PartState.Attention, SpecText.Count(crashes, "tela azul", "telas azuis"), $"Nos últimos {SystemSignals.Days} dias")
            : cuts > 0 ? (PartState.Attention, SpecText.Count(cuts, "desligamento inesperado", "desligamentos inesperados"), $"Nos últimos {SystemSignals.Days} dias. Queda de luz também conta")
            : (PartState.Good, "Nenhuma falha registrada", $"Sem tela azul nem desligamento inesperado nos últimos {SystemSignals.Days} dias");
        var rows = new List<SpecRow>
        {
            new("Edição", SpecText.Clean(w.Edition)),
            new("Versão", SpecText.Clean(w.Release)),
            new("Compilação", SpecText.Clean(w.Build)),
            new("Sistema", SpecText.Clean(w.Architecture)),
            new("Instalado em", SpecText.Day(w.InstalledOn)),
        };
        Add(rows, "Nome do PC", w.ComputerName, SpecPrivacy.Identity);
        Add(rows, "Usuário", w.UserName, SpecPrivacy.Identity);
        return new SpecPart(SpecKind.Windows, "windows", "Sistema", SpecText.Clean(w.Edition) ?? "Windows",
            Join(SpecText.Clean(w.Release), SpecText.Clean(w.Architecture)), state, title, detail, rows);
    }

    private static SpecPart Monitors(IReadOnlyList<MonitorSpec> monitors)
    {
        var rows = new List<SpecRow>();
        for (var i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            var label = monitors.Count == 1 ? "Monitor" : $"Monitor {i + 1}";
            rows.Add(new(label, SpecText.Clean(m.Name)));
            rows.Add(new("Resolução", Screen(m)));
            rows.Add(new("Tamanho", m.Inches is > 0 ? $"{Math.Round(m.Inches.Value)} polegadas" : null));
            rows.Add(new("Ano de fabricação", m.Year is > 1990 ? $"{m.Year}" : null));
            AddSerial(rows, "Número de série", m.Serial);
        }

        return new SpecPart(SpecKind.Monitors, "monitors", "Monitores",
            monitors.Count == 1 ? SpecText.Clean(monitors[0].Name) ?? "Monitor" : SpecText.Count(monitors.Count, "monitor", "monitores"),
            Screen(monitors[0]) ?? string.Empty, PartState.Good, Works, "Ligado e reconhecido pelo Windows", rows);
    }

    private static string? Screen(MonitorSpec m) => m is { Width: { } w, Height: { } h }
        ? Join($"{w} × {h}", m.Hertz is > 1 ? $"{m.Hertz} Hz" : null)
        : null;

    private static SpecPart Network(IReadOnlyList<NetworkSpec> networks)
    {
        var rows = new List<SpecRow>();
        foreach (var n in networks)
        {
            rows.Add(new(n.IsWifi ? "Wi-Fi" : "Rede por cabo", SpecText.Clean(n.Name)));
            rows.Add(new("Situação", IsBroken(n.ProblemCode) ? "Com problema" : n.ProblemCode == Disabled ? "Desativada no Windows" : n.IsConnected ? Join("Conectada", SpecText.Link(n.BitsPerSecond)) : "Desconectada"));
            Add(rows, "Endereço físico (MAC)", n.Mac, SpecPrivacy.Network);
            Add(rows, "Endereço IP", string.Join(", ", n.Addresses), SpecPrivacy.Network);
        }

        var broken = networks.FirstOrDefault(n => IsBroken(n.ProblemCode));
        var (state, title, detail) = broken is null ? (PartState.Good, Works, "O Windows não registra problema nela") : Problem(broken.ProblemCode);
        return new SpecPart(SpecKind.Network, "network", "Rede", networks.Count == 1 ? networks[0].Name : SpecText.Count(networks.Count, "adaptador", "adaptadores"),
            (networks.Any(n => n.IsWifi), networks.Any(n => !n.IsWifi)) switch { (true, true) => "Wi-Fi e cabo", (true, false) => "Wi-Fi", _ => "Cabo" },
            state, title, detail, rows);
    }

    private static SpecPart Sound(IReadOnlyList<SoundSpec> sounds)
    {
        var broken = sounds.FirstOrDefault(s => IsBroken(s.ProblemCode));
        var (state, title, detail) = broken is null ? (PartState.Good, Works, "O Windows não registra problema nele") : Problem(broken.ProblemCode);
        return new SpecPart(SpecKind.Sound, "sound", "Som", sounds.Count == 1 ? sounds[0].Name : SpecText.Count(sounds.Count, "dispositivo", "dispositivos"),
            sounds.Count == 1 ? sounds[0].Name : SpecText.Count(sounds.Count, "dispositivo", "dispositivos"), state, title, detail,
            [.. sounds.Select((s, i) => new SpecRow(sounds.Count == 1 ? "Dispositivo" : $"Dispositivo {i + 1}", s.Name))]);
    }

    private static SpecPart Security(WindowsSpec w)
    {
        var tpm = w.Tpm switch { null => null, "" => "Este PC não tem", var version => $"Versão {version}" };
        var known = w.SecureBoot is not null || w.Tpm is not null;
        var strong = w is { SecureBoot: true, Tpm.Length: > 0 };
        return new SpecPart(SpecKind.Security, "security", "Segurança do PC", "Segurança do PC",
            known ? Join(w.Tpm is { Length: > 0 } ? $"TPM {w.Tpm}" : w.Tpm is "" ? "Sem TPM" : null, w.SecureBoot switch { true => "inicialização segura", false => "sem inicialização segura", _ => null }) : HardwareText.Unknown,
            known ? PartState.Good : PartState.Unknown,
            strong ? "Tudo ligado" : known ? "Dá para reforçar" : "Sem leitura",
            strong ? "O PC confere o Windows antes de abrir" : known ? "Não é defeito. Essas proteções ficam na configuração do BIOS" : "O Windows não informou",
            [
                new("Tipo de inicialização", w.Uefi switch { true => "UEFI", false => "BIOS antigo (Legacy)", _ => null }),
                new("Inicialização segura", SpecText.OnOff(w.SecureBoot)),
                new("TPM", tpm),
            ]);
    }

    private static SpecPart Battery(BatteryStatus b) => new(SpecKind.Battery, "battery", "Bateria", "Bateria",
        b.HealthPercent is { } health ? $"{health}% da original" : HardwareText.Unknown, b.State,
        b.State switch { PartState.Good => "Tudo certo", PartState.Attention => "Perdeu carga", _ => "Sem leitura" },
        b.State == PartState.Attention ? "Guarda bem menos do que quando nova" : b.State == PartState.Good ? "Ainda guarda boa parte da carga original" : "A bateria não informou a capacidade",
        [
            new("Capacidade hoje", WattHours(b.FullMilliwattHours), IsHealth: true),
            new("Capacidade quando nova", WattHours(b.DesignedMilliwattHours), IsHealth: true),
            new("Ciclos de carga", b.Cycles is > 0 ? $"{b.Cycles}" : null, IsHealth: true),
            new("Carga agora", b.ChargePercent is { } charge ? $"{charge}%" : null, IsHealth: true),
        ]);

    public static string? WattHours(long milliwattHours) => milliwattHours > 0 ? (milliwattHours / 1000.0).ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " Wh" : null;

    /// <summary>Peça sem sensor próprio: a saúde vem dos erros que o Windows anotou.</summary>
    private static (PartState State, string Title, string Detail) FromSignals(SystemSignals signals, SignalKind kind)
    {
        var count = signals.Count(kind);
        return !signals.IsAvailable ? (PartState.Unknown, "Sem leitura", "O registro do Windows não respondeu")
            : count == 0 ? (PartState.Good, NoProblem, $"Sem erros de hardware nos últimos {SystemSignals.Days} dias")
            : (PartState.Attention, SpecText.Count(count, "erro registrado", "erros registrados"), $"O Windows corrigiu ou anotou falhas nesta peça nos últimos {SystemSignals.Days} dias");
    }

    /// <summary>Peça desligada de propósito (22) ou que não está encaixada (45) não é defeito.</summary>
    private static bool IsBroken(int code) => code is not (0 or Disabled or 45);

    private static (PartState State, string Title, string Detail) Problem(int code) =>
        (PartState.Attention, "Com problema", $"O Windows não conseguiu usar esta peça (código {code}). Veja a página Drivers");

    private static void AddSerial(List<SpecRow> rows, string label, string? serial) => Add(rows, label, serial, SpecPrivacy.Serial);

    /// <summary>Dado pessoal que não veio nem aparece: "Não informado" ali só confundiria.</summary>
    private static void Add(List<SpecRow> rows, string label, string? value, SpecPrivacy privacy)
    {
        if (SpecText.Clean(value) is { } text)
        {
            rows.Add(new(label, text, privacy));
        }
    }

    private static string? Count(int? count, string one, string many) => count is > 0 ? SpecText.Count(count.Value, one, many) : null;

    private static string? Blank(string? text) => string.IsNullOrEmpty(text) ? null : text;

    private static string Join(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)));

    private static string Join(char separator, params string?[] parts) => string.Join(separator, parts.Where(p => !string.IsNullOrEmpty(p)));
}
