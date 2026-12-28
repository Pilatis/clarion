using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Clarion.Core.Hardware;
using Microsoft.Win32.SafeHandles;

namespace Clarion.App.Services.Hardware;

/// <summary>
/// Conversa direto com um disco. Só faz perguntas: nenhum dos comandos daqui grava ou muda algo.
/// </summary>
internal sealed partial class NativeDisk : IDisposable
{
    private const uint QueryPropertyCode = 0x2D1400;
    private const uint PredictFailureCode = 0x2D1100;
    private const uint SmartReadCode = 0x7C088;

    private const int SeekPenaltyProperty = 7;
    private const int ProtocolProperty = 50;
    private const int TemperatureProperty = 52;

    private const int ProtocolAta = 2;
    private const int ProtocolNvme = 3;
    private const int LogPage = 2;
    private const int NvmeHealthPage = 2;

    /// <summary>Tamanho de STORAGE_PROTOCOL_SPECIFIC_DATA, que vem depois dos 8 primeiros bytes.</summary>
    private const int ProtocolHeader = 40;
    private const int QueryHeader = 8;

    private const uint ReadWrite = 0xC000_0000;
    private const uint ShareAll = 3;
    private const uint OpenExisting = 3;

    private readonly int _number;
    private readonly SafeFileHandle _handle;

    private NativeDisk(int number, SafeFileHandle handle)
    {
        _number = number;
        _handle = handle;
    }

    /// <summary>Abre o disco só para perguntas. Nulo quando ele não existe mais ou não deixa.</summary>
    public static NativeDisk? Open(int number)
    {
        var handle = CreateFile($@"\\.\PhysicalDrive{number}", 0, ShareAll, 0, OpenExisting, 0, 0);
        if (!handle.IsInvalid)
        {
            return new NativeDisk(number, handle);
        }

        handle.Dispose();
        return null;
    }

    /// <summary>O HD está com o motor parado.</summary>
    public bool IsAsleep => GetDevicePowerState(_handle, out var on) && !on;

    /// <summary>Se o disco tem peça que gira. Nulo quando ele não diz.</summary>
    public bool? Spins
    {
        get
        {
            Span<byte> answer = stackalloc byte[12];
            return QueryProperty(SeekPenaltyProperty, [], answer) >= 9 ? answer[8] != 0 : null;
        }
    }

    public DiskReading? ReadNvme()
    {
        Span<byte> page = stackalloc byte[NvmeHealthLog.Length];
        return ReadProtocol(ProtocolNvme, NvmeHealthPage, 0, page) ? NvmeHealthLog.Parse(page) : null;
    }

    public DiskReading ReadAtaStatistics(DiskKind kind)
    {
        var reading = new DiskReading();
        Span<byte> data = stackalloc byte[AtaStatistics.PageLength];
        foreach (var page in AtaStatistics.PagesFor(kind))
        {
            data.Clear();
            if (ReadProtocol(ProtocolAta, AtaStatistics.LogAddress, page, data))
            {
                reading = AtaStatistics.Add(reading, page, data);
            }
        }

        return reading;
    }

    public DiskReading? ReadSmart(string model, string? firmware, DiskKind kind)
    {
        Span<byte> answer = stackalloc byte[4 + SmartTable.Length];
        var predicts = Control(PredictFailureCode, [], answer) >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(answer) != 0;
        var reading = SmartTable.Parse(answer[4..], model, firmware, kind);
        if (reading is null && ReadSmartDirectly(answer[4..]))
        {
            reading = SmartTable.Parse(answer[4..], model, firmware, kind);
        }

        return predicts ? (reading ?? new DiskReading { Source = DiskSource.Smart }) with { PredictsFailure = true } : reading;
    }

    /// <summary>A temperatura que o Windows acompanha e o limite do próprio disco.</summary>
    public DiskReading ReadTemperature()
    {
        Span<byte> answer = stackalloc byte[512];
        var length = QueryProperty(TemperatureProperty, [], answer);
        var (now, hotAt) = Temperature.FromDescriptor(answer[..length]);
        return new DiskReading { Source = now is null ? DiskSource.None : DiskSource.Windows, TemperatureC = now, HotAtC = hotAt };
    }

    public void Dispose() => _handle.Dispose();

    private bool ReadProtocol(int protocol, int page, int subPage, Span<byte> data)
    {
        Span<byte> ask = stackalloc byte[ProtocolHeader];
        ReadOnlySpan<int> fields = [protocol, LogPage, page, subPage, ProtocolHeader, data.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(ask[(i * 4)..], fields[i]);
        }

        Span<byte> answer = stackalloc byte[QueryHeader + ProtocolHeader + data.Length];
        if (QueryProperty(ProtocolProperty, ask, answer) < answer.Length)
        {
            return false;
        }

        answer[(QueryHeader + ProtocolHeader)..].CopyTo(data);
        return true;
    }

    private int QueryProperty(int property, ReadOnlySpan<byte> extra, Span<byte> answer)
    {
        // A pergunta e a resposta usam o mesmo tamanho: alguns drivers recusam se forem diferentes.
        Span<byte> ask = stackalloc byte[Math.Max(answer.Length, QueryHeader + 4)];
        ask.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(ask, property);
        extra.CopyTo(ask[QueryHeader..]);
        return Control(QueryPropertyCode, ask, answer);
    }

    /// <summary>
    /// Pede a tabela S.M.A.R.T. ao disco (SMART READ DATA), para quando o Windows não a repassa.
    /// Este pedido exige abrir com permissão de gravação, mesmo sendo só leitura.
    /// </summary>
    private bool ReadSmartDirectly(Span<byte> table)
    {
        const int askHeader = 32;
        const int answerHeader = 16;
        using var handle = CreateFile($@"\\.\PhysicalDrive{_number}", ReadWrite, ShareAll, 0, OpenExisting, 0, 0);
        if (handle.IsInvalid)
        {
            return false;
        }

        Span<byte> ask = stackalloc byte[askHeader + 1];
        ask.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(ask, SmartTable.Length);
        ReadOnlySpan<byte> readData = [0xD0, 1, 1, 0x4F, 0xC2, 0xA0, 0xB0];
        readData.CopyTo(ask[4..]);
        Span<byte> answer = stackalloc byte[answerHeader + SmartTable.Length];
        if (Control(handle, SmartReadCode, ask, answer) < answer.Length)
        {
            return false;
        }

        answer[answerHeader..].CopyTo(table);
        return true;
    }

    private int Control(uint code, ReadOnlySpan<byte> ask, Span<byte> answer) => Control(_handle, code, ask, answer);

    /// <summary>Quantos bytes vieram; 0 quando o disco recusou.</summary>
    private static int Control(SafeFileHandle handle, uint code, ReadOnlySpan<byte> ask, Span<byte> answer)
    {
        answer.Clear();
        return DeviceIoControl(handle, code, ask, ask.Length, answer, answer.Length, out var length, 0) ? length : 0;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, ReadOnlySpan<byte> input, int inputLength, Span<byte> output, int outputLength, out int returned, nint overlapped);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetDevicePowerState(SafeFileHandle device, [MarshalAs(UnmanagedType.Bool)] out bool on);
}
