using System.Text.Json;
using System.Text.Json.Serialization;

namespace Clarion.Core.IO;

/// <summary>Guarda um valor num arquivo JSON. A troca é atômica: ou o arquivo antigo, ou o novo inteiro.</summary>
public class JsonFileStore<T>(string path)
    where T : class, new()
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly Lock _gate = new();
    private T? _current;

    public T Current
    {
        get
        {
            lock (_gate)
            {
                return _current ??= Load();
            }
        }
    }

    /// <summary>Muda o valor. O que pode se perder sem falta espera na memória (<paramref name="write"/> falso) até a próxima gravação.</summary>
    public void Update(Func<T, T> change, bool write = true)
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

    public void Flush() => Update(value => value);

    private T Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), s_options) ?? new T() : new T();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new T();
        }
    }

    private void Write(T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, s_options));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Disco cheio ou arquivo em uso: segue com o que está na memória e tenta na próxima.
        }
    }
}
