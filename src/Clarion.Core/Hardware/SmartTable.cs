using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace Clarion.Core.Hardware;

/// <summary>Um atributo da tabela S.M.A.R.T.</summary>
/// <remarks>
/// <para><see cref="Current"/>: Valor normalizado pelo fabricante: quanto maior, melhor.</para>
/// <para><see cref="Raw"/>: O número bruto, de 48 bits.</para>
/// </remarks>
public readonly record struct SmartEntry(byte Id, byte Current, byte Worst, ulong Raw);

/// <summary>
/// Lê a tabela S.M.A.R.T. de um disco SATA. Só temperatura, horas e setores têm o mesmo significado
/// em quase todos os discos. Vida e dados gravados mudam de fabricante para fabricante, então só
/// saem para os modelos conhecidos (referência: a base do smartmontools).
/// </summary>
public static partial class SmartTable
{
    public const int Length = 512;

    private const int FirstEntry = 2;
    private const int EntryLength = 12;
    private const int Entries = 30;

    /// <summary>Mais de 20 anos ligado sem parar: o contador deste disco não está em horas.</summary>
    private const long MostHours = 24 * 366 * 20;

    private const long Mebibyte = 1L << 20;
    private const long Gibibyte = 1L << 30;
    private const long Sector = 512;

    /// <summary>Um conjunto de modelos que guarda vida e gravação do mesmo jeito.</summary>
    /// <remarks>
    /// <para><see cref="LifeId"/>: Atributo com a vida que resta, em %.</para>
    /// <para><see cref="LifeInRaw"/>: A vida está no número bruto: em alguns, o normalizado fica parado em 100.</para>
    /// </remarks>
    private sealed record Family(Regex Model, byte LifeId, bool LifeInRaw, byte WrittenId, long WrittenUnit);

    private static readonly Family[] s_families =
    [
        new(Phison(), 231, true, 241, Gibibyte),
        new(Micron(), 202, false, 246, Sector),
        new(Samsung(), 177, false, 241, Sector),
        new(Intel(), 233, false, 241, 32 * Mebibyte),
        new(SiliconMotion(), 169, true, 241, 32 * Mebibyte),
    ];

    /// <summary>Os atributos da tabela. Vazio quando ela não parece uma tabela de verdade.</summary>
    public static IReadOnlyList<SmartEntry> Read(ReadOnlySpan<byte> table)
    {
        if (table.Length < FirstEntry + (Entries * EntryLength))
        {
            return [];
        }

        var list = new List<SmartEntry>(Entries);
        for (var i = 0; i < Entries; i++)
        {
            var bytes = table.Slice(FirstEntry + (i * EntryLength), EntryLength);
            var id = bytes[0];
            if (id is 0 or 0xFF)
            {
                continue;
            }

            if (list.Exists(a => a.Id == id))
            {
                return []; // número repetido: isto não é uma tabela S.M.A.R.T.
            }

            list.Add(new SmartEntry(id, bytes[3], bytes[4],
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[5..]) | ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(bytes[9..]) << 32)));
        }

        return list;
    }

    public static DiskReading? Parse(ReadOnlySpan<byte> table, string model, string? firmware, DiskKind kind)
    {
        ArgumentNullException.ThrowIfNull(model);
        var attributes = Read(table);
        if (attributes.Count == 0)
        {
            return null;
        }

        var family = kind == DiskKind.Hdd ? null : Array.Find(s_families, f => f.Model.IsMatch(model))
            ?? (firmware is not null && PhisonFirmware().IsMatch(firmware) ? s_families[0] : null);
        var hdd = kind == DiskKind.Hdd;
        return new DiskReading
        {
            Source = DiskSource.Smart,
            TemperatureC = Heat(194) ?? Heat(190),
            PowerOnHours = Find(9) is { } hours && (long)(hours.Raw & 0xFFFFFF) is var h and <= MostHours ? h : null,
            PowerCycles = Find(12) is { } cycles ? (long)(cycles.Raw & 0xFFFFFFFF) : null,

            // Em SSD, os atributos 5 e 197 contam blocos de reserva ou nem são usados: não valem como defeito.
            ReallocatedSectors = hdd && Find(5) is { } moved ? (long)(moved.Raw & 0xFFFF) : null,
            PendingSectors = hdd && Find(197) is { } waiting ? (long)(waiting.Raw & 0xFFFFFFFF) : null,
            MediaErrors = (hdd || family is not null) && Find(187) is { } errors ? (long)(errors.Raw & 0xFFFFFFFF)
                : hdd && Find(198) is { } lost ? (long)(lost.Raw & 0xFFFFFFFF) : null,
            UsedPercent = family is not null && Find(family.LifeId) is { } life ? Used(life, family.LifeInRaw) : null,
            WrittenBytes = family is not null && Find(family.WrittenId) is { Raw: > 0 } written
                && written.Raw < ulong.MaxValue / (ulong)family.WrittenUnit ? written.Raw * (ulong)family.WrittenUnit : null,
        };

        SmartEntry? Find(byte id)
        {
            foreach (var attribute in attributes)
            {
                if (attribute.Id == id)
                {
                    return attribute;
                }
            }

            return null;
        }

        static int? Used(SmartEntry life, bool inRaw) =>
            inRaw && life.Raw is >= 1 and <= 100 ? 100 - (int)life.Raw
            : life.Current is >= 1 and <= 100 ? 100 - life.Current : null;

        int? Heat(byte id) => Find(id) is { } heat ? Temperature.Plausible((int)(heat.Raw & 0xFF)) : null;
    }

    [GeneratedRegex(@"^(KINGSTON\s+(SA400|SUV[345]00|SKC([13]00|3[18]0|400)|SV3[01]0|SHSS|SHFS|SS200|SVP200|SEDC|O[CM]\w*P0S3|RBUSNS)|PNY CS(900|1311|2211)|Patriot (Blast|Blaze|Burst|Flare|Ignite)|IRP?-SSDPR|SSDPR-CX400|Corsair Force LE|GIGABYTE GP-GSTFS31|TEAM L3 EVO|SSD Smartbuy|SSD PHISON)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Phison();

    /// <summary>Marcas pequenas usam o mesmo controlador com um nome genérico: só a versão interna entrega.</summary>
    [GeneratedRegex(@"^S[89ABH]F[DM][0-9JLTY][0-9A]\.[0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex PhisonFirmware();

    [GeneratedRegex(@"^((Crucial_)?CT\d+(BX[35]00|MX[1235]00|M5[05]0)SSD|(Micron[_ ]|MTFDDA)(?!.*NVMe))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Micron();

    [GeneratedRegex(@"^SAMSUNG (SSD (7|8)\d0|MZ[7MNY])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Samsung();

    [GeneratedRegex(@"^INTEL SSDSC", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Intel();

    [GeneratedRegex(@"^(ADATA (SP550|SU(630|65[05]|[89]00))|KINGSTON SKC600|CT\d+BX[12]00SSD|Patriot P2[01]0|TS\d+[GT](SSD|MSA))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SiliconMotion();
}
