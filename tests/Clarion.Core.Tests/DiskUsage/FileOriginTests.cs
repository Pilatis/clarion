using Clarion.Core.DiskUsage;

namespace Clarion.Core.Tests.DiskUsage;

public class FileOriginTests
{
    [Theory]
    [InlineData(@"C:\Users\ana\Downloads\setup.exe", "Sua pasta Downloads: algo que você baixou")]
    [InlineData(@"C:\Users\ana\Videos\Captures\a.mp4", "Sua pasta Vídeos")]
    [InlineData(@"C:\Users\ana\AppData\Local\Docker\wsl\disk\docker_data.vhdx", "Dados do Docker (contêineres e imagens)")]
    [InlineData(@"C:\Users\ana\.android\avd\Medium_Phone.avd\sdcard.img", "Emulador do Android (Android Studio)")]
    [InlineData(@"C:\Users\ana\AppData\Local\AppExemplo\vm\rootfs.vhdx", "Dados do programa AppExemplo")]
    [InlineData(@"C:\Users\ana\AppData\Local\Programs\Clarion\Clarion.exe", "Dados do programa Clarion")]
    [InlineData(@"C:\Program Files\Mozilla Firefox\xul.dll", "Arquivos do programa Mozilla Firefox")]
    [InlineData(@"C:\Users\ana\Projetos\app.zip", "Na sua pasta de usuário, em Projetos")]
    public void Describes_where_a_file_belongs(string path, string expected) =>
        Assert.Equal(expected, FileOrigin.Describe(path));

    [Fact]
    public void Reads_the_download_origin()
    {
        const string text = "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://exemplo.com/pagina\r\nHostUrl=https://cdn.exemplo.com/arquivo.zip\r\n";

        var origin = FileOrigin.ParseZoneIdentifier(text);

        Assert.NotNull(origin);
        Assert.Equal(3, origin.Zone);
        Assert.Equal("Internet", origin.ZoneName);
        Assert.Equal("https://cdn.exemplo.com/arquivo.zip", origin.HostUrl);
        Assert.Equal("https://exemplo.com/pagina", origin.ReferrerUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[ZoneTransfer]")]
    public void No_origin_without_data(string? text) => Assert.Null(FileOrigin.ParseZoneIdentifier(text));
}
