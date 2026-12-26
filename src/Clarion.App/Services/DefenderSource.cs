using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Clarion.Core.Security;

namespace Clarion.App.Services;

/// <summary>
/// Lê a situação do antivírus: detalhes pelo WMI do Defender e a resposta geral pela Central de
/// Segurança do Windows, que também conhece outros antivírus. Só consulta.
/// </summary>
public sealed partial class DefenderSource : IAntivirusSource
{
    private const string DefenderScope = @"root\Microsoft\Windows\Defender";
    private const uint AntivirusProvider = 4;

    public AntivirusReading Read() => new(ReadWindowsHealth(), ReadDefender(), ReadThreats());

    public IReadOnlyList<ThreatDetection>? ReadDetections()
    {
        // O achado só traz o número da ameaça; o nome fica em outra lista.
        var names = new Dictionary<long, string>();
        Query("SELECT ThreatID, ThreatName FROM MSFT_MpThreat", item =>
        {
            if (Value(item, "ThreatID") is { } id && Value(item, "ThreatName") is string name)
            {
                names[Convert.ToInt64(id, CultureInfo.InvariantCulture)] = name;
            }
        });

        var list = new List<ThreatDetection>();
        var read = Query("SELECT * FROM MSFT_MpThreatDetection", item =>
        {
            var id = Convert.ToInt64(Value(item, "ThreatID") ?? 0L, CultureInfo.InvariantCulture);
            var status = Convert.ToInt32(Value(item, "ThreatStatusID") ?? 0, CultureInfo.InvariantCulture);
            var resources = Value(item, "Resources") as string[] ?? [];
            list.Add(new ThreatDetection(
                names.GetValueOrDefault(id, "Ameaça"),
                resources.Select(ThreatResource.ToPath).FirstOrDefault(path => path is not null),
                ThreatDetection.ParseStatus(status),
                Date(item, "LastThreatStatusChangeTime") ?? Date(item, "InitialDetectionTime")));
        });
        return read ? [.. list.OrderByDescending(d => d.When)] : null;
    }

    private static DefenderReading? ReadDefender()
    {
        DefenderReading? reading = null;
        Query("SELECT * FROM MSFT_MpComputerStatus", item =>
        {
            var quick = Date(item, "QuickScanEndTime");
            var full = Date(item, "FullScanEndTime");
            reading = new DefenderReading(
                Value(item, "AntivirusEnabled") as bool?,
                Value(item, "RealTimeProtectionEnabled") as bool?,
                Value(item, "AMRunningMode") as string,
                Date(item, "AntivirusSignatureLastUpdated"),
                quick is null || full > quick ? full : quick);
        });
        return reading;
    }

    private static List<ActiveThreat>? ReadThreats()
    {
        var list = new List<ActiveThreat>();
        var read = Query("SELECT * FROM MSFT_MpThreat", item =>
        {
            if (Value(item, "IsActive") is true)
            {
                var resources = Value(item, "Resources") as string[] ?? [];
                list.Add(new ActiveThreat(
                    Value(item, "ThreatName") as string ?? "Ameaça",
                    resources.Select(ThreatResource.ToPath).FirstOrDefault(path => path is not null)));
            }
        });
        return read ? list : null;
    }

    private static AntivirusHealth ReadWindowsHealth()
    {
        try
        {
            // S_FALSE (1) quer dizer que o serviço da Central não está rodando.
            return WscGetSecurityProviderHealth(AntivirusProvider, out var health) != 0
                ? AntivirusHealth.Unknown
                : health switch
                {
                    0 => AntivirusHealth.Good,
                    1 => AntivirusHealth.NotMonitored,
                    2 => AntivirusHealth.Poor,
                    3 => AntivirusHealth.Snoozed,
                    _ => AntivirusHealth.Unknown,
                };
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return AntivirusHealth.Unknown;
        }
    }

    /// <summary>Retorna false se o Windows não respondeu (Defender ausente, serviço parado ou sem permissão).</summary>
    private static bool Query(string wql, Action<ManagementBaseObject> read)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(DefenderScope, wql);
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    read(item);
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException or PlatformNotSupportedException or TypeInitializationException)
        {
            return false;
        }
    }

    // Nem toda versão do Windows tem todos os campos.
    private static object? Value(ManagementBaseObject item, string name)
    {
        try
        {
            return item[name];
        }
        catch (ManagementException)
        {
            return null;
        }
    }

    private static DateTimeOffset? Date(ManagementBaseObject item, string name)
    {
        if (Value(item, name) is not string { Length: > 0 } text)
        {
            return null;
        }

        try
        {
            var date = ManagementDateTimeConverter.ToDateTime(text);
            return date.Year < 2000 ? null : new DateTimeOffset(date); // "nunca" vem como 1601
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    [LibraryImport("wscapi.dll")]
    private static partial int WscGetSecurityProviderHealth(uint providers, out int health);
}
