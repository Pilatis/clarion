using Clarion.Core.Cleaning;
using Clarion.Core.Memory;
using Clarion.Core.Platform;

namespace Clarion.Core.Tests.Fakes;

internal sealed class FakeKnownFolders : IKnownFolders
{
    public const string Profile = @"C:\Users\ana";

    public string UserProfile => Profile;

    public string UserTemp => @"C:\Users\ana\AppData\Local\Temp";

    public string LocalAppData => @"C:\Users\ana\AppData\Local";

    public string RoamingAppData => @"C:\Users\ana\AppData\Roaming";

    public string ProgramData => @"C:\ProgramData";

    public string WindowsDirectory => @"C:\Windows";

    public IReadOnlyList<string> ProtectedFolders { get; } =
    [
        Profile,
        @"C:\Users\ana\Documents",
        @"C:\Users\ana\Desktop",
        @"C:\Users\ana\Downloads",
        @"C:\Users\ana\AppData\Local",
        @"C:\Users\ana\AppData\Roaming",
        @"C:\Windows",
        @"C:\Windows\System32",
        @"C:\Program Files",
    ];
}

internal sealed class FakeProcessInspector : IProcessInspector
{
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsRunning(string processName) => Running.Contains(processName);
}

internal sealed class FakeElevation(bool isAdministrator = false) : IElevation
{
    public bool IsAdministrator { get; set; } = isAdministrator;
}

internal sealed class FakeRecycleBin : IRecycleBin
{
    public RecycleBinInfo Content { get; set; }

    public int EmptyCalls { get; private set; }

    public RecycleBinInfo Query() => Content;

    public bool Empty()
    {
        EmptyCalls++;
        Content = default;
        return true;
    }
}

internal sealed class FakeMemoryInfo : IMemoryInfo
{
    public ulong Total { get; set; } = 16UL * 1024 * 1024 * 1024;

    public ulong Available { get; set; } = 8UL * 1024 * 1024 * 1024;

    public (ulong TotalBytes, ulong AvailableBytes) Read() => (Total, Available);
}

internal sealed class FakeMemoryOptimizer(FakeMemoryInfo memory, ulong freesBytes) : IMemoryOptimizer
{
    public int Calls { get; private set; }

    public MemoryCleanTargets LastTargets { get; private set; }

    public OptimizerResult Optimize(MemoryCleanTargets targets, IReadOnlyCollection<string> excludedProcesses)
    {
        Calls++;
        LastTargets = targets;
        memory.Available = Math.Min(memory.Total, memory.Available + freesBytes);
        return new OptimizerResult(targets, targets, 10, 2);
    }
}
