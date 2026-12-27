using System.Text.Json;
using System.Text.Json.Serialization;

namespace Clarion.Core.Network;

/// <summary>Guarda o histórico da conexão num arquivo. A troca é atômica: ou o arquivo antigo, ou o novo inteiro.</summary>
public sealed class ConnectionStore(string path)
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly Lock _gate = new();
    private ConnectionHistory? _current;

    public ConnectionHistory Current
    {
        get
        {
            lock (_gate)
            {
                return _current ??= Load();
            }
        }
    }

    /// <summary>Muda o histórico. Medições soltas podem esperar para ir ao disco; ajustes e quedas, não.</summary>
    public void Update(Func<ConnectionHistory, ConnectionHistory> change, bool write = true)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_gate)
        {
            _current = change(_current ??= Load());
            if (write)
            {
                Write(_current);
            }
        }
    }

    public void Flush() => Update(h => h);

    private ConnectionHistory Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<ConnectionHistory>(File.ReadAllText(path), s_options) ?? new ConnectionHistory()
                : new ConnectionHistory();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new ConnectionHistory();
        }
    }

    private void Write(ConnectionHistory history)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(history, s_options));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Disco cheio ou arquivo em uso: segue com o que está na memória e tenta na próxima.
        }
    }
}
