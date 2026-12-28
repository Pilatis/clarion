using System.Globalization;
using System.Text;
using Clarion.Core.Hardware;

namespace Clarion.Core.Specs;

/// <summary>O que entra na ficha técnica. O que identifica a pessoa começa de fora.</summary>
public sealed record SheetOptions
{
    public bool Health { get; init; } = true;

    public bool Serials { get; init; }

    public bool Identity { get; init; }

    public bool Network { get; init; }

    internal bool Allows(SpecRow row) => (Health || !row.IsHealth) && row.Privacy switch
    {
        SpecPrivacy.Serial => Serials,
        SpecPrivacy.Identity => Identity,
        SpecPrivacy.Network => Network,
        _ => true,
    };
}

public sealed record SheetLine(string Label, string Value);

public sealed record SheetSection(string Title, IReadOnlyList<SheetLine> Lines);

/// <summary>A ficha técnica pronta para virar PDF, texto ou prévia na tela.</summary>
public sealed record SpecSheet(DateTimeOffset When, IReadOnlyList<SheetSection> Sections)
{
    public const string Title = "Ficha técnica do PC";

    private static readonly CultureInfo s_culture = CultureInfo.GetCultureInfo("pt-BR");

    public string DateText => When.ToString("dd/MM/yyyy", s_culture);

    public string FileName => $"Ficha técnica do PC {When.ToString("yyyy-MM-dd", s_culture)}.pdf";

    public static SpecSheet Create(IReadOnlyList<SpecPart> parts, SheetOptions options, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(options);
        var sections = new List<SheetSection> { new("Resumo", Summary(parts)) };
        if (options.Health)
        {
            // Só o que diz respeito a defeito ou desgaste. "Funcionando" de cada adaptador só encheria a folha.
            sections.Add(new SheetSection("Saúde das peças",
            [
                .. parts.Where(p => p.State != PartState.Unknown
                        && (p.State != PartState.Good || p.Kind is SpecKind.Processor or SpecKind.Memory or SpecKind.Graphics or SpecKind.Disk or SpecKind.Battery or SpecKind.Windows))
                    .Select(p => new SheetLine(p.Kind == SpecKind.Disk ? p.Name : p.Category, p.StateTitle == p.StateDetail ? p.StateTitle : $"{p.StateTitle}. {p.StateDetail}")),
            ]));
        }

        foreach (var part in parts)
        {
            var lines = part.Rows.Where(r => r.IsKnown && options.Allows(r)).Select(r => new SheetLine(r.Label, r.Text)).ToList();
            if (part.Kind is SpecKind.Processor or SpecKind.Graphics)
            {
                lines.Insert(0, new SheetLine("Modelo", part.Name));
            }

            sections.Add(new SheetSection(part.Kind == SpecKind.Disk ? $"{part.Category}: {part.Name}" : part.Category, lines));
        }

        return new SpecSheet(now, [.. sections.Where(s => s.Lines.Count > 0)]);
    }

    /// <summary>A ficha em texto, para colar numa conversa.</summary>
    public string ToText()
    {
        var text = new StringBuilder().Append(Title).Append(", ").AppendLine(DateText);
        foreach (var section in Sections)
        {
            text.AppendLine().AppendLine(section.Title);
            foreach (var line in section.Lines)
            {
                text.Append("  ").Append(line.Label).Append(": ").AppendLine(line.Value);
            }
        }

        return text.ToString();
    }

    private static List<SheetLine> Summary(IReadOnlyList<SpecPart> parts)
    {
        var lines = new List<SheetLine>();
        foreach (var group in parts.GroupBy(p => p.Kind))
        {
            var first = group.First();
            switch (group.Key)
            {
                case SpecKind.Processor:
                    lines.Add(new("Processador", Join(first.Name, first.Summary)));
                    break;
                case SpecKind.Memory:
                    lines.Add(new("Memória", Join(first.Name, first.Rows.FirstOrDefault(r => r.Label == "Velocidade em uso")?.Value)));
                    break;
                case SpecKind.Graphics:
                    lines.Add(new("Placa de vídeo", HardwareText.List([.. group.Select(g => Join(g.Name, g.Rows.FirstOrDefault(r => r.Label == "Memória de vídeo")?.Value))])));
                    break;
                case SpecKind.Disk:
                    lines.Add(new("Armazenamento", HardwareText.List([.. group.Select(g => g.Name)])));
                    break;
                case SpecKind.Board:
                    lines.Add(new("Placa-mãe", first.Name));
                    break;
                case SpecKind.Windows:
                    lines.Add(new("Sistema", Join(first.Name, first.Summary)));
                    break;
            }
        }

        return lines;
    }

    private static string Join(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p)));
}
