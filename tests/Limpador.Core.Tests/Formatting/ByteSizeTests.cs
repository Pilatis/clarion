using Limpador.Core.Formatting;

namespace Limpador.Core.Tests.Formatting;

public class ByteSizeTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(1024L, "1 KB")]
    [InlineData(1536L, "1,5 KB")]
    [InlineData(3_435_973_837L, "3,2 GB")]
    [InlineData(150L * 1024 * 1024, "150 MB")]
    public void Formata_no_padrao_brasileiro(long bytes, string expected) =>
        Assert.Equal(expected, ByteSize.Format(bytes));
}
