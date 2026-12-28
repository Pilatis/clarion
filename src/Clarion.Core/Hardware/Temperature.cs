namespace Clarion.Core.Hardware;

/// <summary>Confere se uma temperatura faz sentido antes de mostrar.</summary>
public static class Temperature
{
    private const int Lowest = 1;
    private const int Highest = 125;

    /// <summary>Peça desligada ou sem sensor costuma responder 0, 255 ou número negativo: nada disso é temperatura.</summary>
    public static int? Plausible(int celsius) => celsius is >= Lowest and <= Highest ? celsius : null;

    public static int? FromKelvin(int kelvin) => Plausible(kelvin - 273);
}
