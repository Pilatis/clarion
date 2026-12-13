using Clarion.Core.Formatting;

namespace Clarion.Core.Tests.Formatting;

public class DurationTests
{
    [Theory]
    [InlineData(4, "quase lá")]
    [InlineData(12, "cerca de 10 s restantes")]
    [InlineData(43, "cerca de 45 s restantes")]
    [InlineData(70, "cerca de 1 min restante")]
    [InlineData(200, "cerca de 3 min restantes")]
    [InlineData(3_600 + 1_500, "cerca de 1 h 25 min restantes")]
    public void Remaining_rounds_like_a_person(int seconds, string expected) =>
        Assert.Equal(expected, Duration.Remaining(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(42, "42 s")]
    [InlineData(185, "3 min 05 s")]
    [InlineData(3_720, "1 h 02 min")]
    public void Elapsed_is_compact(int seconds, string expected) =>
        Assert.Equal(expected, Duration.Elapsed(TimeSpan.FromSeconds(seconds)));
}
