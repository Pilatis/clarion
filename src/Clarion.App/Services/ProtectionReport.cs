using System.Globalization;
using System.Text;
using Clarion.Core.Platform;
using Clarion.Core.Security;
using Microsoft.Win32;

namespace Clarion.App.Services;

/// <summary>
/// Texto com o que o Windows responde sobre a proteção neste PC, para conferir o que funciona.
/// Não leva nomes de arquivo nem dados pessoais.
/// </summary>
public static class ProtectionReport
{
    public static string Build(AntivirusReading reading, ProtectionState state, IElevation elevation)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(elevation);
        var text = new StringBuilder();
        void Line(string name, object? value) =>
            text.AppendLine(CultureInfo.InvariantCulture, $"{name}: {value ?? "não informou"}");

        text.AppendLine("Diagnóstico da proteção do Clarion");
        Line("Windows", $"{Environment.OSVersion.Version} {ReadEdition()}");
        Line("Clarion como administrador", elevation.IsAdministrator ? "sim" : "não");
        Line("Situação no cartão", state);
        Line("Central de Segurança", reading.WindowsHealth);
        Line("Defender respondeu", reading.Defender is null ? "não" : "sim");
        if (reading.Defender is { } defender)
        {
            Line("Antivírus ligado", defender.AntivirusEnabled);
            Line("Tempo real", defender.RealTimeEnabled);
            Line("Modo", defender.RunningMode);
            Line("Lista de vírus", defender.SignaturesUpdated?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            Line("Última verificação", defender.LastScan?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        }

        Line("Lista de ameaças", reading.Threats is null ? "não deu para ler" : $"{reading.Threats.Count} ativas");
        Line("Achados do Defender", DefenderSource.CountDetectionsSince(DateTimeOffset.UnixEpoch) is { } count ? $"{count} registrados" : "não deu para ler");
        Line("Comando do Defender", DefenderScanner.FindExecutable() is null ? "não encontrado" : "encontrado");
        return text.ToString();
    }

    private static string ReadEdition()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return key?.GetValue("EditionID") as string ?? string.Empty;
    }
}
