namespace Limpador.Core.QuickActions;

/// <summary>Tipo de aviso que o app pode mostrar.</summary>
public enum UsageAlertKind
{
    MemoryHigh,
    DiskLow,
}

/// <summary>Um aviso para mostrar ao usuário.</summary>
public sealed record UsageAlert(UsageAlertKind Kind, string Title, string Message);

/// <summary>
/// Decide quando avisar que a memória ou o disco passaram do limite. A memória precisa ficar
/// alta por um tempo (picos curtos não contam) e cada aviso tem um intervalo mínimo para não incomodar.
/// </summary>
public sealed class UsageAlerts
{
    private DateTimeOffset? _memoryHighSince;
    private DateTimeOffset? _lastMemoryAlert;
    private DateTimeOffset? _lastDiskAlert;

    public double MemoryPercentLimit { get; set; } = 90;

    public TimeSpan MemorySustain { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan MemoryCooldown { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Avisa quando o espaço livre fica abaixo desta fração do disco.</summary>
    public double DiskFreeLimit { get; set; } = 0.10;

    public TimeSpan DiskCooldown { get; set; } = TimeSpan.FromHours(6);

    public UsageAlert? OnMemory(double usedPercent, DateTimeOffset now)
    {
        if (usedPercent < MemoryPercentLimit)
        {
            _memoryHighSince = null;
            return null;
        }

        _memoryHighSince ??= now;
        if (now - _memoryHighSince < MemorySustain || (_lastMemoryAlert is { } last && now - last < MemoryCooldown))
        {
            return null;
        }

        _lastMemoryAlert = now;
        return new UsageAlert(
            UsageAlertKind.MemoryHigh,
            $"Memória em {usedPercent:0}%",
            "O PC pode ficar lento. Clique para liberar memória sem fechar programas.");
    }

    public UsageAlert? OnDisk(string driveName, long freeBytes, long totalBytes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(driveName);
        if (totalBytes <= 0 || (double)freeBytes / totalBytes >= DiskFreeLimit)
        {
            return null;
        }

        if (_lastDiskAlert is { } last && now - last < DiskCooldown)
        {
            return null;
        }

        _lastDiskAlert = now;
        var freeGb = freeBytes / 1024d / 1024 / 1024;
        return new UsageAlert(
            UsageAlertKind.DiskLow,
            $"Disco {driveName} quase cheio",
            $"Restam {freeGb:0.0} GB livres. Clique para ver o que dá para liberar.");
    }
}
