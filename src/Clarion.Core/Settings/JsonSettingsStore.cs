using System.Text.Json;
using System.Text.Json.Serialization;
using Clarion.Core.IO;

namespace Clarion.Core.Settings;

/// <summary>Salva as preferências em um arquivo JSON. Arquivo corrompido volta ao padrão.</summary>
public sealed class JsonSettingsStore(string filePath) : ISettingsStore
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string FilePath { get; } = filePath;

    public AppSettings Load()
    {
        try
        {
            return SafeFile.Read(FilePath) is { } text ? JsonSerializer.Deserialize<AppSettings>(text, s_options) ?? new AppSettings() : new AppSettings();
        }
        catch (JsonException)
        {
            SafeFile.KeepBroken(FilePath);
            return new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SafeFile.Write(FilePath, JsonSerializer.Serialize(settings, s_options));
    }
}
