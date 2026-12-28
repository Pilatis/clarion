using System.Diagnostics.Eventing.Reader;
using System.Text.RegularExpressions;
using Clarion.Core.Hardware;

namespace Clarion.App.Services.Hardware;

/// <summary>Procura no registro do Windows os erros de peça dos últimos dias.</summary>
internal static partial class SignalReader
{
    /// <summary>Um disco morrendo enche o registro: passando disso, o número exato já não importa.</summary>
    private const int Most = 5000;

    public static SystemSignals Read()
    {
        var signals = new List<SystemSignal>();
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, Filter()) { TolerateQueryErrors = true, ReverseDirection = true });
            while (signals.Count < Most && reader.ReadEvent() is { } record)
            {
                using (record)
                {
                    if (record.TimeCreated is { } when && SystemSignals.Classify(record.ProviderName, record.Id) is { } kind && !IsBlueScreenEcho(record, kind))
                    {
                        signals.Add(new SystemSignal(kind, new DateTimeOffset(when), kind == SignalKind.DiskError ? DiskNumber(record) : null));
                    }
                }
            }

            return new SystemSignals(signals);
        }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException)
        {
            return SystemSignals.Unavailable;
        }
    }

    private static string Filter()
    {
        var age = (long)TimeSpan.FromDays(SystemSignals.Days).TotalMilliseconds;
        var selects = SystemSignals.Sources.Select(source =>
            $"<Select Path='System'>*[System[Provider[@Name='{source.Provider}'] and ({string.Join(" or ", source.Ids.Select(id => $"EventID={id}"))}) and TimeCreated[timediff(@SystemTime) &lt;= {age}]]]</Select>");
        return $"<QueryList><Query Id='0' Path='System'>{string.Concat(selects)}</Query></QueryList>";
    }

    /// <summary>Depois de uma tela azul o Windows também anota "desligou sem avisar", com o código dela: é a mesma falha.</summary>
    private static bool IsBlueScreenEcho(EventRecord record, SignalKind kind) =>
        kind == SignalKind.UnexpectedShutdown && record.Properties is [{ Value: uint and not 0 }, ..];

    private static int? DiskNumber(EventRecord record)
    {
        foreach (var property in record.Properties)
        {
            if (property.Value is string text && HarddiskName().Match(text) is { Success: true } match)
            {
                return int.Parse(match.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    [GeneratedRegex(@"\\Harddisk(\d{1,4})\\", RegexOptions.IgnoreCase)]
    private static partial Regex HarddiskName();
}
