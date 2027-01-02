using Clarion.Core.IO;

namespace Clarion.Core.Tests.IO;

public sealed class JsonFileStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "clarion-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, "dados.json");

    [Fact]
    public void Guarda_e_le_de_volta()
    {
        new JsonFileStore<Notes>(FilePath).Update(n => n with { Text = "ação" });

        Assert.Equal("ação", new JsonFileStore<Notes>(FilePath).Current.Text);
        Assert.Equal([FilePath], Directory.GetFiles(_folder));
    }

    [Fact]
    public void Arquivo_zerado_por_queda_de_luz_fica_guardado_e_o_app_recomeca()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(FilePath, new byte[64]);
        var store = new JsonFileStore<Notes>(FilePath);

        Assert.Equal(string.Empty, store.Current.Text);
        store.Update(n => n with { Text = "novo" });

        Assert.Equal(64, new FileInfo(FilePath + SafeFile.BrokenExtension).Length);
        Assert.Equal("novo", new JsonFileStore<Notes>(FilePath).Current.Text);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private sealed record Notes
    {
        public string Text { get; init; } = string.Empty;
    }
}
