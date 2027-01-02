using Clarion.Core.IO;

namespace Clarion.Core.Tests.IO;

public sealed class ErrorLogTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("clarion-erros").FullName;

    [Fact]
    public void Um_erro_em_laco_nao_enche_o_disco()
    {
        var log = new ErrorLog(Path.Combine(_folder, "erros.log"), TimeProvider.System, limit: 2000);

        for (var i = 0; i < 500; i++)
        {
            log.Add(new InvalidOperationException($"erro {i}"));
        }

        Assert.Equal(2, Directory.GetFiles(_folder).Length);
        Assert.True(Directory.GetFiles(_folder).Sum(f => new FileInfo(f).Length) < 5000);
        Assert.Contains("erro 499", File.ReadAllText(log.FilePath), StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
