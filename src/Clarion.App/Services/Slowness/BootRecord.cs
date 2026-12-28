using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Clarion.App.Services.Slowness;

/// <summary>Quanto o Windows levou para ligar, medido e registrado por ele mesmo a cada vez que liga.</summary>
internal static class BootRecord
{
    private const string Log = "Microsoft-Windows-Diagnostics-Performance/Operational";
    private const string BootFinished = "*[System[(EventID=100)]]";

    /// <summary>Um registro mais velho que isto não diz como o PC está hoje.</summary>
    private static readonly TimeSpan s_recent = TimeSpan.FromDays(30);

    /// <summary>A vez mais recente. Nulo se o Windows não registrou.</summary>
    public static TimeSpan? Last(DateTime now)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(Log, PathType.LogName, BootFinished) { ReverseDirection = true });
            using var record = reader.ReadEvent();
            return record is null || now - record.TimeCreated > s_recent ? null : Parse(record.ToXml());
        }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or PlatformNotSupportedException
                                          or InvalidOperationException or XmlException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    internal static TimeSpan? Parse(string xml) =>
        XDocument.Parse(xml).Descendants()
            .Where(e => e.Name.LocalName == "Data" && (string?)e.Attribute("Name") == "BootTime")
            .Select(e => long.TryParse(e.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var ms) && ms > 0 ? TimeSpan.FromMilliseconds(ms) : (TimeSpan?)null)
            .FirstOrDefault();
}
