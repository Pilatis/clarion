using Clarion.Core.IO;

namespace Clarion.Core.Tests.IO;

public sealed class FolderSwapTests : IDisposable
{
    private readonly string _base = Directory.CreateTempSubdirectory("clarion-troca").FullName;
    private readonly string _app;
    private readonly string _staging;

    public FolderSwapTests()
    {
        _app = Path.Combine(_base, "Clarion");
        _staging = FolderSwap.StagingFor(_app);
        Put(_app, "Clarion.exe", "1");
        Put(_app, "pt-BR/textos.dll", "1");
        Put(_app, "velho/so-antes.dll", "1");
        Put(_staging, "Clarion.exe", "2");
        Put(_staging, "pt-BR/textos.dll", "2");
        Put(_staging, "novo/so-agora.dll", "2");
    }

    [Fact]
    public void Troca_tudo_e_nao_deixa_restos()
    {
        FolderSwap.Replace(_staging, _app, removeOld: true);

        Assert.Equal(["Clarion.exe=2", "novo/so-agora.dll=2", "pt-BR/textos.dll=2"], Contents());
        Assert.False(Directory.Exists(Path.Combine(_app, "velho")));
        Assert.Equal([_app], Directory.GetDirectories(_base));
    }

    [Fact]
    public void Se_falhar_no_meio_a_versao_antiga_volta_inteira()
    {
        // Uma pasta no lugar do arquivo impede a troca, como um arquivo preso por outro programa.
        Directory.CreateDirectory(Path.Combine(_app, "novo", "so-agora.dll", "ocupado"));

        Assert.ThrowsAny<IOException>(() => FolderSwap.Replace(_staging, _app, removeOld: true));

        Assert.Equal(["Clarion.exe=1", "pt-BR/textos.dll=1", "velho/so-antes.dll=1"], Contents());
        Assert.Equal([_app], Directory.GetDirectories(_base));
    }

    [Fact]
    public void Pasta_com_coisas_da_pessoa_mantem_o_que_nao_e_do_app()
    {
        File.Delete(Path.Combine(_app, "Clarion.exe"));

        FolderSwap.Replace(_staging, _app, removeOld: false);

        Assert.Equal(["Clarion.exe=2", "novo/so-agora.dll=2", "pt-BR/textos.dll=2", "velho/so-antes.dll=1"], Contents());
    }

    [Fact]
    public void Primeira_instalacao_cria_a_pasta()
    {
        Directory.Delete(_app, recursive: true);

        FolderSwap.Replace(_staging, _app, removeOld: false);

        Assert.Equal(3, Contents().Count);
    }

    public void Dispose() => Directory.Delete(_base, recursive: true);

    private static void Put(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private List<string> Contents() =>
        [.. Directory.GetFiles(_app, "*", SearchOption.AllDirectories)
            .Select(f => $"{Path.GetRelativePath(_app, f).Replace('\\', '/')}={File.ReadAllText(f)}")
            .Order(StringComparer.Ordinal)];
}
