using System.Globalization;

namespace Clarion.Core.Drivers;

/// <summary>
/// Junta o que o Windows informa e decide o que mostrar: idade de cada driver, se é do próprio
/// Windows, se o dispositivo tem problema e onde procurar a atualização. Só lê; nunca instala nem remove.
/// </summary>
public static class DriverInventory
{
    public const int RecentYears = 2;
    public const int OldYears = 4;

    private const string WindowsUpdateUrl = "ms-settings:windowsupdate-optionalupdates";

    private static readonly (string[] Names, string Label, string Url)[] s_vendors =
    [
        (["nvidia"], "Site da NVIDIA", "https://www.nvidia.com/pt-br/drivers/"),
        (["advanced micro devices", "amd", "ati technologies"], "Site da AMD", "https://www.amd.com/pt/support/download/drivers.html"),
        (["intel"], "Assistente da Intel", "https://www.intel.com.br/content/www/br/pt/support/detect.html"),
        (["dell"], "Suporte da Dell", "https://www.dell.com/support/home/pt-br"),
        (["hewlett", "hp inc", "hp "], "Suporte da HP", "https://support.hp.com/br-pt/drivers"),
        (["lenovo"], "Suporte da Lenovo", "https://pcsupport.lenovo.com/br/pt"),
        (["asus", "asustek"], "Suporte da ASUS", "https://www.asus.com/br/support/"),
        (["acer"], "Suporte da Acer", "https://www.acer.com/br-pt/support"),
        (["samsung"], "Suporte da Samsung", "https://www.samsung.com/br/support/"),
        (["logitech", "logi "], "Suporte da Logitech", "https://support.logi.com/"),
    ];

    public static IReadOnlyList<DriverEntry> Build(
        IEnumerable<DriverRecord> drivers,
        IEnumerable<DeviceProblem> problems,
        ComputerInfo computer,
        DateTime now)
    {
        ArgumentNullException.ThrowIfNull(drivers);
        ArgumentNullException.ThrowIfNull(problems);
        ArgumentNullException.ThrowIfNull(computer);

        var problemById = problems
            .Where(p => !string.IsNullOrWhiteSpace(p.DeviceId) && p.Code != 0)
            .GroupBy(p => p.DeviceId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var list = new List<DriverEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var driver in drivers)
        {
            if (string.IsNullOrWhiteSpace(driver.DeviceId) || string.IsNullOrWhiteSpace(driver.DeviceName) || !seen.Add(driver.DeviceId))
            {
                continue;
            }

            problemById.TryGetValue(driver.DeviceId, out var problem);
            list.Add(Assess(driver, problem?.Code ?? 0, computer, now));
        }

        // Dispositivos com problema que nem aparecem na lista de drivers (normalmente: sem driver nenhum).
        foreach (var problem in problemById.Values.Where(p => !seen.Contains(p.DeviceId)))
        {
            var record = new DriverRecord(problem.DeviceId, problem.Name ?? "Dispositivo desconhecido", problem.DeviceClass,
                problem.Manufacturer, null, null, null, null, null, null, null);
            list.Add(Assess(record, problem.Code, computer, now));
        }

        return [.. list
            .OrderByDescending(e => e.Health != DriverHealth.Ok)
            .ThenBy(e => DriverClasses.Order(e.ClassKey))
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static DriverEntry Assess(DriverRecord driver, int problemCode, ComputerInfo computer, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(computer);
        var health = HealthOf(problemCode);
        return new DriverEntry(
            driver.DeviceId,
            driver.DeviceName?.Trim() is { Length: > 0 } name ? name : "Dispositivo desconhecido",
            DriverClasses.Key(driver.DeviceClass),
            DriverClasses.Name(driver.DeviceClass),
            DriverClasses.IsMain(driver.DeviceClass),
            Clean(driver.Manufacturer),
            Clean(driver.Provider),
            Clean(driver.Version),
            driver.Date,
            driver.IsSigned,
            Clean(driver.Signer),
            Clean(driver.InfName),
            Clean(driver.HardwareId),
            AgeOf(driver, now),
            health,
            problemCode,
            problemCode == 0 ? null : ProblemText(problemCode),
            SourceFor(driver, computer));
    }

    /// <summary>
    /// Drivers da Microsoft são do próprio Windows e muitos mostram a data fixa 21/06/2006 mesmo
    /// sendo atuais; por isso não contam como antigos.
    /// </summary>
    public static bool IsFromWindows(DriverRecord driver)
    {
        ArgumentNullException.ThrowIfNull(driver);
        return driver.Provider?.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) == true;
    }

    public static DriverAge AgeOf(DriverRecord driver, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(driver);
        if (IsFromWindows(driver))
        {
            return DriverAge.Windows;
        }

        if (driver.Date is not { } date || date.Year < 1995)
        {
            return DriverAge.Unknown;
        }

        if (date > now.AddYears(-RecentYears))
        {
            return DriverAge.Recent;
        }

        return date > now.AddYears(-OldYears) ? DriverAge.Check : DriverAge.Old;
    }

    public static DriverHealth HealthOf(int code) => code switch
    {
        0 => DriverHealth.Ok,
        28 => DriverHealth.Missing,
        22 => DriverHealth.Disabled,
        _ => DriverHealth.Problem,
    };

    /// <summary>Os códigos do Gerenciador de Dispositivos, explicados sem jargão.</summary>
    public static string ProblemText(int code) => code switch
    {
        1 => "O dispositivo não está configurado direito.",
        3 => "O driver pode estar corrompido ou faltando memória.",
        10 => "O dispositivo não consegue iniciar.",
        12 => "Não há recursos livres para este dispositivo (conflito com outro).",
        14 => "Precisa reiniciar o PC para funcionar.",
        18 => "O driver precisa ser reinstalado.",
        19 => "O Windows não consegue ler a configuração deste dispositivo.",
        21 => "O Windows está removendo este dispositivo.",
        22 => "O dispositivo está desativado.",
        24 => "O dispositivo não está presente ou não funciona direito.",
        28 => "Não tem driver instalado.",
        29 => "Desativado pelo firmware (BIOS) do computador.",
        31 => "O Windows não consegue carregar o driver.",
        32 => "O serviço do driver está desativado.",
        37 => "O driver não conseguiu iniciar.",
        39 => "O driver está corrompido ou faltando.",
        43 => "O Windows parou o dispositivo porque ele relatou um problema.",
        45 => "O dispositivo não está conectado agora.",
        48 => "O Windows bloqueou este driver por problemas conhecidos.",
        52 => "O Windows não conseguiu verificar a assinatura do driver.",
        _ => string.Create(CultureInfo.InvariantCulture, $"O Windows informou um problema (código {code})."),
    };

    /// <summary>
    /// Placa de vídeo e afins: site do fabricante do chip. O resto da marca do PC, se for conhecida.
    /// Drivers do Windows e casos sem fabricante conhecido: Windows Update (atualizações opcionais).
    /// </summary>
    public static UpdateSource SourceFor(DriverRecord driver, ComputerInfo computer)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(computer);
        if (!IsFromWindows(driver))
        {
            if ((Vendor(driver.Provider) ?? Vendor(driver.Manufacturer)) is { } chip)
            {
                return chip;
            }

            if (Vendor(computer.Manufacturer) is { } pc)
            {
                return pc;
            }
        }

        return new UpdateSource("Windows Update", WindowsUpdateUrl, IsWindowsUpdate: true);
    }

    /// <summary>Site de suporte do fabricante do computador, quando é uma marca conhecida.</summary>
    public static UpdateSource? ComputerSupport(ComputerInfo computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return Vendor(computer.Manufacturer);
    }

    public static DriverSummary Summarize(IReadOnlyCollection<DriverEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return new DriverSummary(
            entries.Count,
            entries.Count(e => e.IsMain),
            entries.Count(e => e.NeedsAttention),
            entries.Count(e => e.Health != DriverHealth.Ok),
            entries.Count(e => e.Age == DriverAge.Old),
            entries.Count(e => e.Age == DriverAge.Check),
            entries.Count(e => e.IsSigned == false),
            entries.Count(e => e.Age == DriverAge.Windows));
    }

    private static UpdateSource? Vendor(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var text = name.Trim().ToLowerInvariant() + " ";
        foreach (var (names, label, url) in s_vendors)
        {
            if (names.Any(n => text.StartsWith(n, StringComparison.Ordinal) || text.Contains(" " + n, StringComparison.Ordinal)))
            {
                return new UpdateSource(label, url, IsWindowsUpdate: false);
            }
        }

        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
