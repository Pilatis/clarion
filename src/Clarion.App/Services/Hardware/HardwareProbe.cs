using Clarion.Core.Hardware;
using Clarion.Core.Specs;

namespace Clarion.App.Services.Hardware;

/// <summary>De onde vêm os números das peças. Todas as perguntas podem demorar: nunca na tela.</summary>
public interface IHardwareProbe
{
    /// <summary>Nulo quando o Windows não respondeu, que é diferente de não haver discos.</summary>
    IReadOnlyList<DiskIdentity>? ListDisks();

    DiskStatus ReadDisk(DiskIdentity disk, DiskReading? last);

    IReadOnlyList<GpuStatus> ReadGpus();

    /// <summary>A temperatura do processador, ou por que ela falta.</summary>
    ProcessorStatus ReadProcessor();

    BatteryStatus? ReadBattery();

    SystemSignals ReadSignals();

    PcSpecs ReadSpecs();
}

/// <summary>As peças deste PC.</summary>
public sealed class HardwareProbe(ProcessorHeat processor) : IHardwareProbe
{
    public IReadOnlyList<DiskIdentity>? ListDisks() => DiskReader.List();

    public DiskStatus ReadDisk(DiskIdentity disk, DiskReading? last) => DiskReader.Read(disk, last);

    public IReadOnlyList<GpuStatus> ReadGpus() => GpuReader.Read();

    public ProcessorStatus ReadProcessor() => processor.Read();

    public BatteryStatus? ReadBattery() => BatteryReader.Read();

    public SystemSignals ReadSignals() => SignalReader.Read();

    public PcSpecs ReadSpecs() => SpecReader.Read();
}
