using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Clarion.App.Controls;

/// <summary>
/// As peças 3D da Clari (corpo, braços e objetos), em Assets/Clari. Cada tamanho de tela usa uma
/// versão reduzida já na leitura: a imagem fica lisa mesmo num ícone de 44 pixels, e desenhar 30
/// vezes por segundo sai barato. As versões são lidas uma vez e divididas por todas as Claris.
/// Só para a thread da interface.
/// </summary>
internal sealed class MascotSprites
{
    /// <summary>Tamanho, no quadro de 200 x 200, de um ponto da imagem de onde as peças saíram.</summary>
    public const double UnitsPerPixel = 0.232;

    // Cada nível tem metade da definição do anterior
    private static readonly MascotSprites?[] s_levels = new MascotSprites?[5];

    private MascotSprites(double pixelsPerUnit)
    {
        Body = Load("corpo", 570 * UnitsPerPixel, pixelsPerUnit);
        RaisedArm = Load("braco-alto", 172 * UnitsPerPixel, pixelsPerUnit);
        LoweredArm = Load("braco-baixo", 131 * UnitsPerPixel, pixelsPerUnit);
        Magnifier = Load("lupa", 60.6, pixelsPerUnit);
        Broom = Load("vassoura", 42.6, pixelsPerUnit);
        Shield = Load("escudo", 56.1, pixelsPerUnit);
    }

    public Sprite Body { get; }

    /// <summary>O braço direito levantado, com a mão aberta; o esquerdo é o espelho.</summary>
    public Sprite RaisedArm { get; }

    /// <summary>O braço esquerdo abaixado; o direito é o espelho.</summary>
    public Sprite LoweredArm { get; }

    public Sprite Magnifier { get; }

    public Sprite Broom { get; }

    public Sprite Shield { get; }

    /// <summary>As peças na menor definição que ainda cobre <paramref name="pixelsPerUnit"/>.</summary>
    public static MascotSprites For(double pixelsPerUnit)
    {
        const double full = 1 / UnitsPerPixel;
        var level = pixelsPerUnit > 0 ? (int)Math.Floor(Math.Log2(full / pixelsPerUnit)) : 0;
        level = Math.Clamp(level, 0, s_levels.Length - 1);
        return s_levels[level] ??= new MascotSprites(full / (1 << level));
    }

    private static Sprite Load(string name, double width, double pixelsPerUnit)
    {
        var uri = new Uri($"pack://application:,,,/Clarion;component/Assets/Clari/{name}.png");
        var original = BitmapDecoder.Create(uri, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var height = width * original.PixelHeight / original.PixelWidth;

        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = Math.Min(original.PixelWidth, (int)Math.Ceiling(width * pixelsPerUnit));
        image.EndInit();
        image.Freeze();
        return new Sprite(image, width, height);
    }

    /// <summary>Uma peça e o tamanho dela no quadro.</summary>
    internal sealed record Sprite(ImageSource Image, double Width, double Height);
}
