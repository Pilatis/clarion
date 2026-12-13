using Limpador.Core.Cleaning;
using Limpador.Core.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Limpador.Core.Tests.Cleaning;

internal sealed class CleanupTestContext
{
    public static readonly DateTime Now = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    public FakeFileSystem Files { get; } = new();

    public FakeRecycleBin RecycleBin { get; } = new();

    public FakeProcessInspector Processes { get; } = new();

    public FakeElevation Elevation { get; } = new();

    public FakeKnownFolders Folders { get; } = new();

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(Now));

    public CleanupScanner Scanner => new(Files, RecycleBin, Processes, Elevation, Folders, Time);

    public CleanupExecutor Executor => new(Files, RecycleBin, Processes, Time);

    public CleanupCatalog Catalog => new(Folders, Files);

    public static DateTime DaysAgo(int days) => Now.AddDays(-days);
}
