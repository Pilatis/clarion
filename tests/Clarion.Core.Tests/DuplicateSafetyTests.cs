using Clarion.Core.Duplicates;
using Clarion.Core.Tests.Fakes;

namespace Clarion.Core.Tests;

public class DuplicateSafetyTests
{
    private static readonly DateTime s_when = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts.bak")]
    [InlineData(@"C:\Program Files\App\data\imagem.png")]
    [InlineData(@"C:\Program Files (x86)\App\leia.pdf")]
    [InlineData(@"C:\ProgramData\Microsoft\foto.jpg")]
    [InlineData(@"C:\Users\Lu\AppData\Local\Google\Chrome\video.mp4")]
    [InlineData(@"C:\Users\Lu\Documents\projeto\.git\objects\ab\cdef")]
    [InlineData(@"C:\Users\Lu\Documents\site\node_modules\lib\logo.png")]
    [InlineData(@"C:\Users\Lu\source\App\bin\Release\icone.png")]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Jogo\musica.ogg")]
    [InlineData(@"C:\Users\Lu\Downloads\programa\biblioteca.dll")]
    [InlineData(@"C:\Users\Lu\Documents\App\config.ini")]
    [InlineData(@"C:\Users\Lu\Documents\Ferramentas\rodar.exe")]
    [InlineData(@"C:\$Recycle.Bin\S-1-5\foto.jpg")]
    public void Leaves_out_system_program_game_and_tool_files(string path)
    {
        Assert.NotNull(DuplicateSafety.WhyExcluded(path, windowsFolder: @"C:\Windows"));
    }

    [Theory]
    [InlineData(@"C:\Users\Lu\Pictures\praia.jpg")]
    [InlineData(@"C:\Users\Lu\Downloads\instalador.exe")]
    [InlineData(@"C:\Users\Lu\Desktop\setup.exe")]
    [InlineData(@"C:\Users\Lu\Documents\Windows\manual.pdf")]
    [InlineData(@"C:\Users\Lu\Desktop\Fontes\__history\uApp.pas.~610~")]
    [InlineData(@"D:\Backup\Videos\aniversario.mp4")]
    public void Keeps_user_files(string path)
    {
        Assert.Null(DuplicateSafety.WhyExcluded(path, windowsFolder: @"C:\Windows"));
    }

    [Theory]
    [InlineData(FileAttributes.Hidden)]
    [InlineData(FileAttributes.System)]
    [InlineData(FileAttributes.Offline)]
    [InlineData((FileAttributes)0x00400000)]
    public void Leaves_out_hidden_system_and_cloud_only_files(FileAttributes attributes)
    {
        Assert.NotNull(DuplicateSafety.WhyExcluded(@"C:\Users\Lu\Pictures\praia.jpg", attributes));
    }

    [Fact]
    public void Finder_never_compares_protected_files()
    {
        var files = new FakeFileSystem()
            .AddFile(@"C:\Users\Lu\Pictures\a.jpg", 200_000, s_when)
            .AddFile(@"C:\Users\Lu\Downloads\a.jpg", 200_000, s_when)
            .AddFile(@"C:\Users\Lu\AppData\Local\x\a.jpg", 200_000, s_when)
            .AddFile(@"C:\Users\Lu\Pictures\oculto.jpg", 200_000, s_when, FileAttributes.Hidden);
        var report = new DuplicateFinder(files, new SameContent()).Find([@"C:\Users\Lu"], minSize: 1);

        var group = Assert.Single(report.Groups);
        Assert.Equal(2, group.Files.Count);
        Assert.Equal(2, report.FilesProtected);
        Assert.DoesNotContain(group.Files, f => f.Path.Contains("AppData", StringComparison.Ordinal));
    }

    [Fact]
    public void Groups_files_repeated_between_the_same_folders()
    {
        static DuplicateGroup Group(string name, params string[] folders) =>
            new(1000, name, [.. folders.Select(f => new DuplicateFile($@"{f}\{name}", 1000, s_when))]);

        var clusters = DuplicateFolders.Cluster(
        [
            Group("a.pas", @"C:\Desktop\Fontes", @"C:\Downloads\Fontes"),
            Group("foto.jpg", @"C:\Pictures", @"C:\Downloads"),
            Group("b.pas", @"C:\Downloads\Fontes", @"C:\Desktop\Fontes"),
            Group("c.pas", @"C:\Desktop\Fontes", @"C:\Downloads\Fontes"),
        ]);

        Assert.Equal(2, clusters.Count);
        Assert.True(clusters[0].IsFolderCopy);
        Assert.Equal(3, clusters[0].Groups.Count);
        Assert.Equal(3000, clusters[0].WastedBytes);
        Assert.False(clusters[1].IsFolderCopy);
    }

    [Fact]
    public void Copies_in_the_same_folder_stay_as_separate_cards()
    {
        var one = new DuplicateGroup(10, "h1", [new(@"C:\P\a.jpg", 10, s_when), new(@"C:\P\a (1).jpg", 10, s_when)]);
        var two = new DuplicateGroup(10, "h2", [new(@"C:\P\b.jpg", 10, s_when), new(@"C:\P\b (1).jpg", 10, s_when)]);

        Assert.Equal(2, DuplicateFolders.Cluster([one, two]).Count);
    }

    [Fact]
    public void Recognizes_project_folders()
    {
        var files = new FakeFileSystem()
            .AddFile(@"C:\Users\Lu\Desktop\Fontes\Projeto.dproj", 10, s_when)
            .AddFile(@"C:\Users\Lu\Desktop\Fontes\__history\uApp.pas.~1~", 10, s_when)
            .AddFile(@"C:\Users\Lu\Pictures\Viagem\foto.jpg", 10, s_when);

        Assert.True(ProjectMarkers.LooksLikeProject(files, @"C:\Users\Lu\Desktop\Fontes\__history"));
        Assert.True(ProjectMarkers.LooksLikeProject(files, @"C:\Users\Lu\Desktop\Fontes"));
        Assert.False(ProjectMarkers.LooksLikeProject(files, @"C:\Users\Lu\Pictures\Viagem"));
    }

    private sealed class SameContent : IFileReader
    {
        public Stream OpenRead(string path) => new MemoryStream(new byte[200_000]);
    }
}
