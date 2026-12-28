using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Clarion.Core.Network;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace Clarion.App.Services.Connection;

/// <summary>O uso por app desde que a contagem começou.</summary>
/// <param name="Apps">Apps, do que mais usou no último minuto para o que menos usou.</param>
/// <param name="IsComplete">Falso se o Windows avisou que descartou parte dos avisos.</param>
public sealed record TrafficReading(IReadOnlyList<AppTraffic> Apps, bool IsComplete);

/// <summary>Conta quanto cada app usa a internet.</summary>
public interface IAppTrafficSource : IDisposable
{
    /// <summary>Começa a contar. Falso se o Windows não deixou.</summary>
    bool StartListening();

    void StopListening();

    TrafficReading Read();
}

/// <summary>
/// Ouve os avisos de rede do próprio Windows (ETW), que dizem o processo e o tamanho de cada envio.
/// Não vê o conteúdo nem guarda os endereços. Só escuta com a página Conexão aberta.
/// </summary>
public sealed class AppTrafficSource : IAppTrafficSource
{
    private const string SessionName = "Clarion-Internet";
    private const ulong Ipv4AndIpv6 = 0x30;
    private static readonly Guid s_kernelNetwork = new("7dd42a49-5329-4832-8dfd-43d979153a88");

    private readonly Lock _gate = new();
    private readonly Dictionary<int, (string Name, string? Path, long Seen)> _processes = [];
    private TrafficMeter _meter = new(0);
    private TraceEventSession? _session;

    public bool StartListening()
    {
        lock (_gate)
        {
            if (_session is not null)
            {
                return true;
            }

            TraceEventSession? session = null;
            try
            {
                // Uma sessão esquecida por uma queda do app é reaproveitada pelo mesmo nome.
                session = new TraceEventSession(SessionName) { StopOnDispose = true, BufferSizeMB = 16 };
                session.EnableProvider(s_kernelNetwork, TraceEventLevel.Informational, Ipv4AndIpv6);
                var meter = _meter = new TrafficMeter(Second(DateTime.UtcNow));
                var source = session.Source;
                source.AllEvents += data => Count(data, meter);
                new Thread(() => Listen(source)) { IsBackground = true, Name = "Clarion.Internet" }.Start();
                _session = session;
                return true;
            }
            catch (Exception error) when (error is UnauthorizedAccessException or COMException or Win32Exception or DllNotFoundException
                                              or EntryPointNotFoundException or InvalidOperationException or ArgumentException or NotImplementedException)
            {
                session?.Dispose();
                return false;
            }
        }
    }

    public void StopListening()
    {
        lock (_gate)
        {
            _session?.Dispose();
            _session = null;
        }
    }

    public void Dispose() => StopListening();

    public TrafficReading Read()
    {
        lock (_gate)
        {
            if (_session is null)
            {
                return new TrafficReading([], IsComplete: true);
            }

            return new TrafficReading(_meter.Read(Second(DateTime.UtcNow), Describe), _session.EventsLost == 0);
        }
    }

    private static long Second(DateTime utc) => utc.Ticks / TimeSpan.TicksPerSecond;

    private static void Listen(TraceEventDispatcher source)
    {
        try
        {
            source.Process();
        }
        catch (Exception error) when (error is COMException or Win32Exception or ObjectDisposedException or InvalidOperationException)
        {
            // A sessão foi fechada.
        }
    }

    private static void Count(TraceEvent data, TrafficMeter meter)
    {
        var id = (int)data.ID;
        var (six, received) = id switch
        {
            10 or 42 => (false, false),
            11 or 43 => (false, true),
            26 or 58 => (true, false),
            27 or 59 => (true, true),
            _ => (false, (bool?)null),
        };
        var addressLength = six ? 16 : 4;
        if (received is not { } down || data.ProviderGuid != s_kernelNetwork || data.EventDataLength < 8 + (2 * addressLength))
        {
            return;
        }

        // Processo, tamanho, endereço de lá e endereço daqui, nesta ordem.
        Span<byte> bytes = stackalloc byte[40];
        unsafe
        {
            new ReadOnlySpan<byte>((void*)data.DataStart, 8 + (2 * addressLength)).CopyTo(bytes);
        }

        // Entre dois aparelhos da casa, não conta.
        if (TrafficMeter.IsInternet(new IPAddress(bytes.Slice(8, addressLength)), new IPAddress(bytes.Slice(8 + addressLength, addressLength))))
        {
            meter.Add(
                BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]), down,
                Second(data.TimeStamp.ToUniversalTime()));
        }
    }

    private (string Name, string? Path)? Describe(int id)
    {
        var now = Stopwatch.GetTimestamp();

        // O Windows reaproveita números de processo: confere de novo de tempos em tempos.
        if (_processes.TryGetValue(id, out var known) && Stopwatch.GetElapsedTime(known.Seen, now) < TimeSpan.FromSeconds(10))
        {
            return (known.Name, known.Path);
        }

        try
        {
            using var process = Process.GetProcessById(id);
            var name = process.ProcessName;

            // Processo protegido fica sem o caminho e, por isso, sem o botão de pausar.
            var path = ProcessPath.Find(id);
            _processes[id] = (name, path, now);
            return (name, path);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return known.Name is null ? null : (known.Name, known.Path);
        }
    }
}
