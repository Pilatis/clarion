using Clarion.Core.Formatting;

namespace Clarion.Core.Tests.Formatting;

public class PercentTests
{
    [Theory]
    [InlineData(0, "0%")]
    [InlineData(-1, "0%")]
    [InlineData(double.NaN, "0%")]
    [InlineData(0.004, "<0,01%")]
    [InlineData(0.25, "0,25%")]
    [InlineData(0.3, "0,3%")]
    [InlineData(3.42, "3,4%")]
    [InlineData(27.4, "27%")]
    public void Small_values_keep_their_decimals(double value, string expected) =>
        Assert.Equal(expected, Percent.Format(value));
}
