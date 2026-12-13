namespace Limpador.Core.Processes;

/// <summary>Processos essenciais do Windows: o app nunca finaliza, nem mexe na memória deles.</summary>
public static class SystemProcesses
{
    private static readonly HashSet<string> s_names = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "lsaiso", "svchost", "fontdrvhost", "dwm", "MsMpEng", "audiodg", "sihost", "ctfmon",
        "explorer", "spoolsv", "WUDFHost", "LsaIso", "NisSrv", "SecurityHealthService",
    };

    /// <summary>Indica se o processo é essencial (finalizá-lo pode travar ou reiniciar o Windows).</summary>
    public static bool IsProtected(string processName) => s_names.Contains(processName);

    /// <summary>Indica se a limpeza de memória deve pular o processo.</summary>
    public static bool SkipForMemoryTrim(string processName) =>
        processName is "System" or "Idle" or "Registry" or "Memory Compression" or "Secure System"
        || string.Equals(processName, "smss", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "csrss", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "wininit", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "winlogon", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "services", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "lsass", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "MsMpEng", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "audiodg", StringComparison.OrdinalIgnoreCase);
}
