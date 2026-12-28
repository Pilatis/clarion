using System.Diagnostics;
using System.Globalization;
using Clarion.App.Services.Hardware;
using Clarion.Core.Hardware;
using Clarion.Core.Specs;
using Xunit.Abstractions;

namespace Clarion.Windows.Tests;

/// <summary>Compara a Saúde do PC com o que o próprio Windows responde pelo PowerShell.</summary>
public class HardwareNumbersTests(ITestOutputHelper output)
{
    private readonly HardwareProbe _probe = new();

    [Fact]
    public void Disks_are_the_ones_windows_lists()
    {
        var disks = _probe.ListDisks();
        Assert.NotNull(disks);
        var expected = PowerShellReference.Lines("Get-PhysicalDisk | Sort-Object {[int]$_.DeviceId} | % { \"$($_.DeviceId);$($_.Size)\" }");
        Assert.Equal(expected, disks.OrderBy(d => d.Number).Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Number};{d.SizeBytes}")));

        var system = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        Assert.Single(disks, d => d.Letters.Contains(system));
        foreach (var disk in disks)
        {
            var clock = Stopwatch.StartNew();
            var status = _probe.ReadDisk(disk, null);
            output.WriteLine($"{disk} => {status.Reading} {status.Verdict.State} [{string.Join(',', status.Verdict.Issues)}] em {clock.ElapsedMilliseconds} ms");

            // Disco virtual não informa nada: precisa ficar sem número, nunca com zero inventado.
            Assert.True(status.Reading?.TemperatureC is null or (> 0 and < 120));
            Assert.NotEqual(PartState.Critical, status.Verdict.State);
        }
    }

    [Fact]
    public void Specs_match_windows()
    {
        var specs = _probe.ReadSpecs();
        var parts = SpecBuilder.Build(specs, HardwareSnapshot.Empty);
        output.WriteLine(SpecSheet.Create(parts, new SheetOptions(), DateTimeOffset.Now).ToText());

        Assert.Equal(PowerShellReference.Ask("(Get-CimInstance Win32_Processor | Select -First 1).Name"), specs.Processor!.Name.Trim());
        Assert.Equal(PowerShellReference.Ask("(Get-CimInstance Win32_Processor | Measure NumberOfCores -Sum).Sum"), $"{specs.Processor.Cores}");
        Assert.Equal(PowerShellReference.Ask("(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory"), $"{specs.Memory!.UsableBytes}");
        Assert.StartsWith(PowerShellReference.Ask("(Get-CimInstance Win32_OperatingSystem).BuildNumber"), specs.Windows!.Build, StringComparison.Ordinal);
        Assert.Equal(PowerShellReference.Ask("$env:firmware_type") is { Length: > 0 } type ? type == "UEFI" : specs.Windows.Uefi, specs.Windows.Uefi);

        var pdf = SpecSheetPdf.Write(SpecSheet.Create(parts, new SheetOptions(), DateTimeOffset.Now));
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
    }

    /// <summary>Um erro de disco de mentira no registro prova que a busca funciona, e não só que voltou vazia.</summary>
    [Fact]
    public void Disk_errors_in_the_windows_log_are_found()
    {
        var before = _probe.ReadSignals();
        Assert.True(before.IsAvailable);
        PowerShellReference.Ask("Write-EventLog -LogName System -Source disk -EventId 7 -EntryType Error -Message teste");

        var after = _probe.ReadSignals();
        foreach (var signal in after.Signals!.Take(20))
        {
            output.WriteLine(signal.ToString());
        }

        Assert.Equal(before.Count(SignalKind.DiskError) + 1, after.Count(SignalKind.DiskError));
        Assert.InRange(after.Last(SignalKind.DiskError)!.When, DateTimeOffset.Now.AddMinutes(-1), DateTimeOffset.Now.AddMinutes(1));
    }

    [Fact]
    public void Missing_parts_are_silent_and_not_zero()
    {
        var clock = Stopwatch.StartNew();
        var gpus = _probe.ReadGpus();
        var battery = _probe.ReadBattery();
        output.WriteLine($"{string.Join("; ", gpus)} | bateria {battery} em {clock.ElapsedMilliseconds} ms");

        Assert.All(gpus, g => Assert.True(g.TemperatureC is null or (> 0 and < 130)));
        if (PowerShellReference.Ask("@(Get-CimInstance Win32_Battery).Count") == "0")
        {
            Assert.Null(battery);
        }
    }
}
