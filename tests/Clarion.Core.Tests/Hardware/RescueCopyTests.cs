using Clarion.Core.Hardware;

namespace Clarion.Core.Tests.Hardware;

public sealed class RescueCopyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "clarion-copia-" + Guid.NewGuid().ToString("N"));
    private readonly string _from;
    private readonly string _to;

    public RescueCopyTests()
    {
        _from = Path.Combine(_root, "origem");
        _to = Path.Combine(_root, "destino");
        Write("fotos/praia.jpg", "praia");
        Write("notas.txt", "notas");
        Write("$RECYCLE.BIN/velho.txt", "x");
    }

    [Fact]
    public async Task Copies_everything_but_the_system_folders_and_keeps_the_origin()
    {
        var result = await RunAsync();

        Assert.Equal((2, 0, false), (result.Copied, result.Failed.Count, result.Stopped));
        Assert.Equal("praia", File.ReadAllText(Path.Combine(_to, "fotos", "praia.jpg")));
        Assert.False(Directory.Exists(Path.Combine(_to, "$RECYCLE.BIN")));
        Assert.True(File.Exists(Path.Combine(_from, "notas.txt")));
        Assert.Empty(Directory.GetFiles(_to, "*.parcial", SearchOption.AllDirectories));
        Assert.Equal(File.GetLastWriteTimeUtc(Path.Combine(_from, "notas.txt")), File.GetLastWriteTimeUtc(Path.Combine(_to, "notas.txt")));
    }

    [Fact]
    public async Task Running_again_only_copies_what_changed()
    {
        await RunAsync();
        Write("notas.txt", "notas novas");

        var again = await RunAsync();

        Assert.Equal((1, 1), (again.Copied, again.AlreadyThere));
        Assert.Equal("notas novas", File.ReadAllText(Path.Combine(_to, "notas.txt")));
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_does_not_stop_the_others()
    {
        using var locked = new FileStream(Path.Combine(_from, "notas.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var result = await RunAsync();

        Assert.Equal(1, result.Copied);
        Assert.EndsWith("notas.txt", Assert.Single(result.Failed), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stopping_says_it_stopped()
    {
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        Assert.True((await RescueCopy.RunAsync([new RescueFolder(_from, _to)], null, stop.Token)).Stopped);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Task<RescueResult> RunAsync() => RescueCopy.RunAsync([new RescueFolder(_from, _to)], null, CancellationToken.None);

    private void Write(string name, string text)
    {
        var path = Path.Combine(_from, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
