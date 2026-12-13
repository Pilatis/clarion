namespace Limpador.Core.Startup;

/// <summary>
/// O Windows guarda se um programa de inicialização está ligado numa chave "StartupApproved",
/// com 12 bytes: o primeiro é par quando está ligado (02) e ímpar quando desligado (03);
/// os 8 últimos são a data em que foi desligado. É o mesmo formato do Gerenciador de Tarefas.
/// </summary>
public static class StartupApproval
{
    public const int ValueLength = 12;

    /// <summary>Sem valor gravado, o Windows considera o programa ligado.</summary>
    public static bool IsEnabled(byte[]? value) => value is not { Length: > 0 } || (value[0] & 1) == 0;

    public static byte[] Create(bool enabled, DateTime nowUtc)
    {
        var value = new byte[ValueLength];
        value[0] = enabled ? (byte)0x02 : (byte)0x03;
        if (!enabled)
        {
            BitConverter.GetBytes(nowUtc.ToFileTimeUtc()).CopyTo(value, 4);
        }

        return value;
    }
}

/// <summary>Tira o caminho do executável de uma linha de comando do Registro.</summary>
public static class CommandLine
{
    private static readonly string[] s_executableExtensions = [".exe", ".com", ".bat", ".cmd", ".lnk"];

    public static string? ExtractExecutable(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var text = Environment.ExpandEnvironmentVariables(command.Trim());
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }

        // Sem aspas: o caminho pode ter espaços, então procura até a extensão do executável.
        foreach (var ext in s_executableExtensions)
        {
            var index = text.IndexOf(ext, StringComparison.OrdinalIgnoreCase);
            if (index > 0)
            {
                return text[..(index + ext.Length)];
            }
        }

        var space = text.IndexOf(' ');
        return space > 0 ? text[..space] : text;
    }
}
