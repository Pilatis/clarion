namespace Clarion.Core.Drivers;

/// <summary>Um driver como o Windows informa (Win32_PnPSignedDriver).</summary>
public sealed record DriverRecord(
    string DeviceId,
    string? DeviceName,
    string? DeviceClass,
    string? Manufacturer,
    string? Provider,
    string? Version,
    DateTime? Date,
    bool? IsSigned,
    string? Signer,
    string? InfName,
    string? HardwareId);

/// <summary>Um dispositivo com problema no Gerenciador de Dispositivos (Win32_PnPEntity).</summary>
public sealed record DeviceProblem(string DeviceId, string? Name, string? DeviceClass, string? Manufacturer, int Code);

/// <summary>Marca e modelo do computador, para apontar o site de suporte certo.</summary>
public sealed record ComputerInfo(string? Manufacturer, string? Model);

/// <summary>Quão velho é o driver.</summary>
public enum DriverAge
{
    /// <summary>Driver que vem com o Windows; atualiza pelo Windows Update.</summary>
    Windows,

    /// <summary>Menos de 2 anos.</summary>
    Recent,

    /// <summary>De 2 a 4 anos: vale conferir se saiu versão nova.</summary>
    Check,

    /// <summary>4 anos ou mais.</summary>
    Old,

    /// <summary>Sem data informada.</summary>
    Unknown,
}

/// <summary>Como o dispositivo está funcionando.</summary>
public enum DriverHealth
{
    Ok,

    /// <summary>O Windows não achou driver para ele.</summary>
    Missing,

    /// <summary>Desativado por alguém.</summary>
    Disabled,

    /// <summary>Qualquer outro código de erro do Gerenciador de Dispositivos.</summary>
    Problem,
}

/// <summary>Onde procurar a atualização.</summary>
public sealed record UpdateSource(string Label, string Url, bool IsWindowsUpdate);

/// <summary>Um driver já avaliado, pronto para a tela.</summary>
public sealed record DriverEntry(
    string DeviceId,
    string Name,
    string ClassKey,
    string ClassName,
    bool IsMainClass,
    string? Manufacturer,
    string? Provider,
    string? Version,
    DateTime? Date,
    bool? IsSigned,
    string? Signer,
    string? InfName,
    string? HardwareId,
    DriverAge Age,
    DriverHealth Health,
    int ProblemCode,
    string? ProblemText,
    UpdateSource Update)
{
    /// <summary>Problemas, drivers sem assinatura e drivers de fabricante com 4 anos ou mais.</summary>
    public bool NeedsAttention => Health != DriverHealth.Ok || IsSigned == false || Age == DriverAge.Old;

    /// <summary>Aparece na visão principal: classes que a pessoa reconhece ou qualquer coisa que precise de atenção.</summary>
    public bool IsMain => IsMainClass || Health != DriverHealth.Ok;
}

/// <summary>Resumo da página.</summary>
public sealed record DriverSummary(int Total, int Main, int Attention, int Problems, int Old, int Check, int NotSigned, int FromWindows);

/// <summary>Lê drivers e problemas do Windows.</summary>
public interface IDriverSource
{
    IReadOnlyList<DriverRecord> ReadDrivers();

    IReadOnlyList<DeviceProblem> ReadProblems();

    ComputerInfo ReadComputer();
}
