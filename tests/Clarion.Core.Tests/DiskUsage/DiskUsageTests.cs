using Clarion.Core.DiskUsage;
using Clarion.Core.IO;
using Clarion.Core.Tests.Fakes;

namespace Clarion.Core.Tests.DiskUsage;

public class DiskUsageScannerTests
{
    private const long Mb = 1024 * 1024;
    private static readonly DateTime s_date = new(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc);

    private static FakeFileSystem Sample() => new FakeFileSystem()
        .AddDirectory(@"C:\")
        .AddDirectory(@"C:\Users")
        .AddDirectory(@"C:\Users\ana")
        .AddDirectory(@"C:\Users\ana\Videos")
        .AddDirectory(@"C:\Users\ana\Tiny")
        .AddFile(@"C:\pagefile.sys", 800 * Mb, s_date)
        .AddFile(@"C:\Users\ana\Videos\ferias.mp4", 300 * Mb, s_date)
        .AddFile(@"C:\Users\ana\Videos\aula.mkv", 100 * Mb, s_date)
        .AddFile(@"C:\Users\ana\setup.exe", 50 * Mb, s_date)
        .AddFile(@"C:\Users\ana\Tiny\nota.txt", 1024, s_date);

    [Fact]
    public void Sums_folder_sizes_from_the_bottom_up()
    {
        var report = new DiskUsageScanner(Sample()).Scan(@"C:\");

        Assert.Equal((1250 * Mb) + 1024, report.Root.Size);
        var users = Assert.Single(report.Root.Children);
        Assert.Equal("Users", users.Name);
        var lucas = Assert.Single(users.Children);
        Assert.Equal((450 * Mb) + 1024, lucas.Size);
        Assert.Equal(50 * Mb, lucas.OwnFilesSize);
        Assert.Equal(5, report.FileCount);
    }

    [Fact]
    public void Drops_tiny_folders_from_the_tree_but_keeps_their_size()
    {
        var report = new DiskUsageScanner(Sample()).Scan(@"C:\");

        var lucas = report.Root.Children[0].Children[0];
        Assert.DoesNotContain(lucas.Children, c => c.Name == "Tiny");
        Assert.Equal("Videos", Assert.Single(lucas.Children).Name);
        Assert.Equal((450 * Mb) + 1024, lucas.Size);
    }

    [Fact]
    public void Keeps_only_the_largest_files_in_order()
    {
        var report = new DiskUsageScanner(Sample()).Scan(@"C:\", maxFiles: 3, maxPerKind: 0);

        Assert.Equal(["pagefile.sys", "ferias.mp4", "aula.mkv"], report.LargestFiles.Select(f => f.Name));
        Assert.Equal(@"C:\Users\ana\Videos", report.LargestFiles[1].Folder);
    }

    [Fact]
    public void Groups_space_by_kind()
    {
        var report = new DiskUsageScanner(Sample()).Scan(@"C:\");

        var video = report.Kinds.Single(k => k.Kind == FileKind.Video);
        Assert.Equal(400 * Mb, video.Size);
        Assert.Equal(2, video.Count);
        Assert.Equal(FileKind.Sistema, report.Kinds[0].Kind);
    }

    [Fact]
    public void Can_be_cancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => new DiskUsageScanner(Sample()).Scan(@"C:\", cancellationToken: cts.Token));
    }

    [Fact]
    public void Small_kinds_still_have_their_largest_files_listed()
    {
        // Três vídeos grandes e muitas fotos pequenas: com só 3 vagas no geral, as fotos
        // sumiriam. As vagas por tipo garantem as maiores de cada tipo.
        var fs = new FakeFileSystem();
        for (var i = 0; i < 3; i++)
        {
            fs.AddFile($@"C:\v\filme{i}.mp4", (500 + i) * Mb, DateTime.UtcNow);
        }

        for (var i = 0; i < 20; i++)
        {
            fs.AddFile($@"C:\f\foto{i:00}.jpg", (i + 1) * 1024, DateTime.UtcNow);
        }

        var report = new DiskUsageScanner(fs).Scan(@"C:\", maxFiles: 3, maxPerKind: 5);

        var photos = report.LargestFiles.Where(f => f.Kind == FileKind.Imagem).Select(f => f.Name).ToList();
        Assert.Equal(["foto19.jpg", "foto18.jpg", "foto17.jpg", "foto16.jpg", "foto15.jpg"], photos);
        Assert.Equal(3, report.LargestFiles.Count(f => f.Kind == FileKind.Video));
        Assert.Equal(20, report.Kinds.Single(k => k.Kind == FileKind.Imagem).Count);
    }

    [Fact]
    public void Subtract_updates_the_folder_and_every_parent()
    {
        var report = new DiskUsageScanner(Sample()).Scan(@"C:\");
        var videos = report.Root.Children[0].Children[0].Children[0];

        videos.Subtract(300 * Mb, ownFile: true);

        Assert.Equal(100 * Mb, videos.Size);
        Assert.Equal(100 * Mb, videos.OwnFilesSize);
        Assert.Equal((950 * Mb) + 1024, report.Root.Size);
    }
}

public class FileKindsTests
{
    [Theory]
    [InlineData(@"C:\a\filme.MP4", FileKind.Video)]
    [InlineData(@"C:\a\foto.heic", FileKind.Imagem)]
    [InlineData(@"C:\a\setup.msi", FileKind.Instalador)]
    [InlineData(@"C:\a\backup.7z", FileKind.Compactado)]
    [InlineData(@"C:\a\win11.iso", FileKind.ImagemDeDisco)]
    [InlineData(@"C:\pagefile.sys", FileKind.Sistema)]
    [InlineData(@"C:\a\semextensao", FileKind.Outro)]
    [InlineData(@"C:\a\.gitignore", FileKind.Outro)]
    public void Classifies_by_extension(string path, FileKind expected) =>
        Assert.Equal(expected, FileKinds.Classify(path));
}

public class RemovalGuardTests
{
    private static readonly RemovalGuard s_guard = new([@"C:\Windows", @"C:\Program Files", @"C:\ProgramData"]);

    [Theory]
    [InlineData(@"C:\pagefile.sys")]
    [InlineData(@"C:\hiberfil.sys")]
    [InlineData(@"C:\Windows\Installer\abc.msi")]
    [InlineData(@"C:\Program Files\App\big.dat")]
    [InlineData(@"C:\ProgramData\x.bin")]
    [InlineData(@"C:\$Recycle.Bin\S-1\$R1.zip")]
    [InlineData(@"D:\System Volume Information\x")]
    public void Blocks_system_files(string path) => Assert.False(s_guard.CanRemove(path));

    [Theory]
    [InlineData(@"C:\Users\ana\Downloads\win11.iso")]
    [InlineData(@"D:\Filmes\ferias.mp4")]
    [InlineData(@"C:\Users\ana\Videos\pagefile.sys")]
    public void Allows_user_files(string path) => Assert.True(s_guard.CanRemove(path));
}

public class TreemapLayoutTests
{
    [Fact]
    public void Areas_are_proportional_and_fill_the_bounds()
    {
        double[] values = [6, 6, 4, 3, 2, 2, 1];
        var bounds = new TreemapRect(0, 0, 600, 400);

        var rects = TreemapLayout.Squarify(values, bounds);

        var total = values.Sum();
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(bounds.Area * values[i] / total, rects[i].Area, 3);
            Assert.InRange(rects[i].X, -0.001, 600.001);
            Assert.InRange(rects[i].Y, -0.001, 400.001);
            Assert.InRange(rects[i].X + rects[i].Width, 0, 600.001);
            Assert.InRange(rects[i].Y + rects[i].Height, 0, 400.001);
        }

        Assert.Equal(bounds.Area, rects.Sum(r => r.Area), 3);
    }

    [Fact]
    public void Blocks_do_not_overlap()
    {
        var rects = TreemapLayout.Squarify([50, 20, 10, 10, 5, 5], new TreemapRect(0, 0, 300, 200));

        for (var i = 0; i < rects.Count; i++)
        {
            for (var j = i + 1; j < rects.Count; j++)
            {
                var a = rects[i];
                var b = rects[j];
                var overlapX = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
                var overlapY = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
                Assert.False(overlapX > 0.001 && overlapY > 0.001, $"{i} e {j} se sobrepõem");
            }
        }
    }

    [Fact]
    public void Empty_or_zero_values_give_empty_rects()
    {
        var rects = TreemapLayout.Squarify([0, 0], new TreemapRect(0, 0, 100, 100));
        Assert.All(rects, r => Assert.Equal(0, r.Area));
    }
}

public class PathGuardNameTests
{
    [Theory]
    [InlineData(@"C:\Users\ana", "ana", @"C:\Users")]
    [InlineData(@"C:\Users", "Users", @"C:\")]
    [InlineData(@"C:\", "", null)]
    public void Splits_windows_paths(string path, string name, string? parent)
    {
        Assert.Equal(name, PathGuard.FileName(path));
        Assert.Equal(parent, PathGuard.ParentOf(path));
    }
}
