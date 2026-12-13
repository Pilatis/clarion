using System.Runtime.Versioning;
using Limpador.Core.Native;

namespace Limpador.Core.Processes;

/// <summary>Tempos acumulados do processador (ocioso, núcleo do sistema e usuário).</summary>
public readonly record struct CpuTimes(long Idle, long Kernel, long User);

/// <summary>Lê os tempos acumulados do processador.</summary>
public interface ICpuTimesSource
{
    CpuTimes Read();
}

[SupportedOSPlatform("windows")]
public sealed class WindowsCpuTimesSource : ICpuTimesSource
{
    public CpuTimes Read() => NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user)
        ? new CpuTimes(idle, kernel, user)
        : default;
}

/// <summary>Uso total da CPU entre uma leitura e a seguinte, de 0 a 100.</summary>
public sealed class CpuMeter(ICpuTimesSource source)
{
    private CpuTimes? _previous;

    /// <summary>Devolve o uso desde a última chamada. A primeira chamada devolve 0.</summary>
    public double Sample()
    {
        var now = source.Read();
        var previous = _previous;
        _previous = now;
        if (previous is not { } before)
        {
            return 0;
        }

        // No Windows o tempo de "kernel" já inclui o tempo ocioso.
        var idle = now.Idle - before.Idle;
        var total = (now.Kernel - before.Kernel) + (now.User - before.User);
        return total <= 0 ? 0 : Math.Clamp((total - idle) * 100.0 / total, 0, 100);
    }
}
