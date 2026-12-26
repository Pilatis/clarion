using System.Text;
using Clarion.Core.Duplicates;
using Clarion.Core.Tests.Fakes;

namespace Clarion.Core.Tests;

public class DuplicateFinderTests
{
    private static readonly DateTime s_old = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime s_new = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    private sealed class Disk : IFileReader
    {
        public FakeFileSystem Files { get; } = new();

        public Dictionary<string, byte[]> Content { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Locked { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Disk Add(string path, byte[] content, DateTime? when = null)
        {
            Files.AddFile(path, content.Length, when ?? s_old);
            Content[path] = content;
            return this;
        }

        public Stream OpenRead(string path) => Locked.Contains(path) ? throw new IOException("em uso") : new MemoryStream(Content[path]);
    }

    private static byte[] Bytes(int size, byte seed)
    {
        var data = new byte[size];
        for (var i = 0; i < size; i++)
        {
            data[i] = (byte)((i * 31) + seed);
        }

        return data;
    }

    [Fact]
    public void Finds_identical_files_and_ignores_same_size_different_content()
    {
        var photo = Bytes(300_000, 1);
        var other = Bytes(300_000, 1);
        other[150_123] ^= 0xFF; // muda um byte no meio: só a comparação completa pega
        var disk = new Disk()
            .Add(@"C:\Users\Lu\Pictures\praia.jpg", photo)
            .Add(@"C:\Users\Lu\Downloads\praia (1).jpg", photo, s_new)
            .Add(@"C:\Users\Lu\Pictures\quase.jpg", other)
            .Add(@"C:\Users\Lu\Documents\outro.pdf", Bytes(200_000, 9));

        var report = new DuplicateFinder(disk.Files, disk).Find([@"C:\Users\Lu"], minSize: 1);

        var group = Assert.Single(report.Groups);
        Assert.Equal(2, group.Files.Count);
        Assert.Equal(300_000, group.WastedBytes);
        Assert.DoesNotContain(group.Files, f => f.Path.EndsWith("quase.jpg", StringComparison.Ordinal));
    }

    [Fact]
    public void Small_files_are_compared_whole_and_tiny_files_are_skipped()
    {
        var disk = new Disk()
            .Add(@"C:\A\a.txt", Encoding.UTF8.GetBytes("igual"))
            .Add(@"C:\A\b.txt", Encoding.UTF8.GetBytes("igual"))
            .Add(@"C:\A\c.bin", Bytes(20_000, 3))
            .Add(@"C:\A\d.bin", Bytes(20_000, 3));

        var report = new DuplicateFinder(disk.Files, disk).Find([@"C:\A"], minSize: 1024);

        var group = Assert.Single(report.Groups);
        Assert.Equal(20_000, group.Size);
    }

    [Fact]
    public void Unreadable_files_are_left_out_and_nested_roots_are_read_once()
    {
        var data = Bytes(50_000, 5);
        var disk = new Disk()
            .Add(@"C:\U\x.mp4", data)
            .Add(@"C:\U\Videos\x.mp4", data)
            .Add(@"C:\U\Videos\y.mp4", data);
        disk.Locked.Add(@"C:\U\Videos\y.mp4");

        var report = new DuplicateFinder(disk.Files, disk).Find([@"C:\U", @"C:\U\Videos"], minSize: 1);

        var group = Assert.Single(report.Groups);
        Assert.Equal(2, group.Files.Count);
        Assert.Equal(3, report.FilesScanned);
    }

    [Fact]
    public void Keeper_is_the_original_not_the_copy_in_downloads()
    {
        var files = new[]
        {
            new DuplicateFile(@"C:\Users\Lu\Downloads\foto (1).jpg", 10, s_old),
            new DuplicateFile(@"C:\Users\Lu\Pictures\Viagem\foto.jpg", 10, s_new),
            new DuplicateFile(@"C:\Users\Lu\Pictures\foto - Cópia.jpg", 10, s_old),
        };

        Assert.EndsWith(@"Viagem\foto.jpg", KeepRule.ChooseKeeper(files).Path, StringComparison.Ordinal);
    }

    [Fact]
    public void Keeper_falls_back_to_the_oldest()
    {
        var files = new[]
        {
            new DuplicateFile(@"D:\Backup\musica.mp3", 10, s_new),
            new DuplicateFile(@"D:\Musicas\musica.mp3", 10, s_old),
        };

        Assert.StartsWith(@"D:\Musicas", KeepRule.ChooseKeeper(files).Path, StringComparison.Ordinal);
    }
}
