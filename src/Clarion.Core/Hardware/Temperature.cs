using System.Buffers.Binary;

namespace Clarion.Core.Hardware;

/// <summary>Confere se uma temperatura faz sentido antes de mostrar.</summary>
public static class Temperature
{
    private const int Lowest = 1;
    private const int Highest = 125;

    /// <summary>Peça desligada ou sem sensor costuma responder 0, 255 ou número negativo: nada disso é temperatura.</summary>
    public static int? Plausible(int celsius) => celsius is >= Lowest and <= Highest ? celsius : null;

    public static int? FromKelvin(int kelvin) => Plausible(kelvin - 273);

    /// <summary>
    /// Lê a resposta do Windows sobre a temperatura de um disco (STORAGE_TEMPERATURE_DATA_DESCRIPTOR):
    /// quanto está agora e a partir de quanto o próprio disco se considera quente.
    /// </summary>
    public static (int? Now, int? HotAt) FromDescriptor(ReadOnlySpan<byte> data)
    {
        const int header = 24;
        const int sensor = 16;
        if (data.Length < header + sensor)
        {
            return (null, null);
        }

        var hot = BinaryPrimitives.ReadInt16LittleEndian(data[10..]);
        var sensors = BinaryPrimitives.ReadUInt16LittleEndian(data[12..]);
        return (sensors > 0 ? Plausible(BinaryPrimitives.ReadInt16LittleEndian(data[(header + 2)..])) : null, Plausible(hot));
    }
}
