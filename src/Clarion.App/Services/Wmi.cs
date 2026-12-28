using System.Management;

namespace Clarion.App.Services;

/// <summary>Consultas ao WMI, o banco de dados do Windows sobre as peças. Um WMI com defeito nunca derruba quem pergunta.</summary>
internal static class Wmi
{
    public const string Storage = @"root\Microsoft\Windows\Storage";
    public const string Hardware = @"root\wmi";

    /// <summary>Lê cada resultado. Devolve falso quando a pergunta não pôde ser feita, que é diferente de não haver resultado.</summary>
    public static bool Query(string wql, Action<ManagementBaseObject> read, string scope = @"root\cimv2")
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, wql);
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    try
                    {
                        read(item);
                    }
                    catch (ManagementException)
                    {
                        // Um item com dados quebrados não derruba a lista toda.
                    }
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException
                                       or PlatformNotSupportedException or TypeInitializationException)
        {
            return false;
        }
    }

    public static string? Text(this ManagementBaseObject item, string name) =>
        item[name]?.ToString() is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    /// <summary>Qualquer tipo de número do WMI, inclusive os que vêm como texto.</summary>
    public static long? Number(this ManagementBaseObject item, string name) =>
        item[name] switch
        {
            null => null,
            char letter => letter,
            ulong big => big <= long.MaxValue ? (long)big : null,
            IConvertible value => long.TryParse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture), out var number) ? number : null,
            _ => null,
        };

    public static DateTime? Date(this ManagementBaseObject item, string name)
    {
        if (item.Text(name) is not { } text)
        {
            return null;
        }

        try
        {
            return ManagementDateTimeConverter.ToDateTime(text);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
