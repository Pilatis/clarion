using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Clarion.App.Controls;

namespace Clarion.Windows.Tests;

/// <summary>A Clari é montada com imagens: confere que elas vão dentro do app e que cada humor desenha alguma coisa.</summary>
public sealed class MascotTests
{
    private static readonly int[] s_sizes = [44, 136, 230];

    [Fact]
    public void Every_mood_draws_her_at_every_size() => OnInterfaceThread(() =>
    {
        foreach (var mood in Enum.GetValues<MascotMood>())
        {
            foreach (var size in s_sizes)
            {
                var covered = Coverage(new Mascot { Mood = mood }, size);
                Assert.True(covered is > 0.25 and < 0.75, $"{mood} em {size} px cobriu {covered:P0} do quadro");
            }
        }
    });

    [Theory]
    [InlineData(0)]
    [InlineData(-90)]
    [InlineData(90)]
    [InlineData(180)]
    public void Pointing_reaches_the_side_she_points_to(double angle) => OnInterfaceThread(() =>
    {
        // Nos 12 px da beirada, acima da mão abaixada, só o braço esticado chega (uns 140 pontos; o resto, no máximo 11)
        var pixels = Draw(new Mascot { Mood = MascotMood.Pointing, PointAngle = angle }, 216);
        var left = Painted(pixels, 216, new Int32Rect(0, 0, 12, 134));
        var right = Painted(pixels, 216, new Int32Rect(204, 0, 12, 134));

        Assert.Equal(angle == 180, left > 60);
        Assert.Equal(angle == 0, right > 60);
    });

    private static double Coverage(Mascot mascot, int size) =>
        Painted(Draw(mascot, size), size, new Int32Rect(0, 0, size, size)) / (double)(size * size);

    private static int Painted(byte[] pixels, int size, Int32Rect area) =>
        Enumerable.Range(area.Y, area.Height).Sum(y =>
            Enumerable.Range(area.X, area.Width).Count(x => pixels[(((y * size) + x) * 4) + 3] > 128));

    private static byte[] Draw(Mascot mascot, int size)
    {
        mascot.Measure(new Size(size, size));
        mascot.Arrange(new Rect(0, 0, size, size));
        mascot.UpdateLayout();
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(mascot);
        var pixels = new byte[size * size * 4];
        bitmap.CopyPixels(pixels, size * 4, 0);
        return pixels;
    }

    /// <summary>O WPF só desenha numa thread STA, e só acha os arquivos do app depois que <see cref="Application"/> se registra.</summary>
    private static void OnInterfaceThread(Action action)
    {
        RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(action));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException(failure.Message, failure);
        }
    }
}
