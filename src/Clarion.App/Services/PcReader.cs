using Clarion.App.Services.Hardware;
using Clarion.Core.Assistant;
using Clarion.Core.Processes;
using Clarion.Core.Programs;
using Clarion.Core.Specs;
using Clarion.Core.Startup;

namespace Clarion.App.Services;

/// <summary>
/// Junta a ficha do PC para a Clari responder com os dados de verdade. Aproveita o que as telas já leem
/// e só trabalha com o chat à vista. Nada disso sai do PC.
/// </summary>
public sealed class PcReader(HardwareMonitor hardware, UsageService usage, AppIconService icons, IStartupPrograms startup, IInstalledPrograms programs)
{
    /// <summary>Quanto a primeira resposta espera pelas leituras. O que não chegou fica de fora dela.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(4);

    /// <summary>Programas entram e saem: depois disso, as listas são lidas de novo.</summary>
    private static readonly TimeSpan s_fresh = TimeSpan.FromMinutes(5);

    /// <summary>Quantos programas abertos bastam para responder "o que está pesando".</summary>
    private const int TopApps = 8;

    private UsageSnapshot? _usage;
    private Task<IReadOnlyList<StartupEntry>>? _startup;
    private Task<IReadOnlyList<InstalledProgram>>? _programs;
    private Task<PcSpecs>? _specs;
    private DateTime _listed;
    private bool _isWatching;

    /// <summary>O chat está à vista: começa as leituras. Saiu da tela: para.</summary>
    public void Watch(bool isVisible)
    {
        if (isVisible == _isWatching)
        {
            return;
        }

        _isWatching = isVisible;
        if (!isVisible)
        {
            usage.Updated -= OnUsage;
            usage.Stop();
            return;
        }

        usage.Updated += OnUsage;
        usage.Start();
        ReadLists();
    }

    public async Task<PcReading> ReadAsync(PageFindings pages)
    {
        ReadLists();
        await Task.WhenAny(Task.WhenAll(_specs!, _startup!, _programs!), Task.Delay(s_patience));
        return new PcReading
        {
            Specs = Result(_specs),
            Hardware = hardware.Current,
            OpenApps = _usage is { } snapshot ? Heaviest(snapshot.Apps) : [],
            Startup = Result(_startup),
            Programs = Result(_programs),
            Pages = pages,
        };
    }

    private void OnUsage(object? sender, UsageSnapshot snapshot) => _usage = snapshot;

    private void ReadLists()
    {
        if (_startup is not null && DateTime.UtcNow - _listed < s_fresh)
        {
            return;
        }

        _listed = DateTime.UtcNow;
        _specs = hardware.GetSpecsAsync();
        _startup = Task.Run(startup.List);
        _programs = Task.Run(() => InstalledProgramReader.Read(programs.ReadKeys()));
    }

    private List<OpenApp> Heaviest(IReadOnlyList<AppUsage> apps) =>
    [
        .. apps.OrderByDescending(a => a.WorkingSetBytes).Take(TopApps)
            .Union(apps.OrderByDescending(a => a.CpuPercent).Take(TopApps))
            .Select(a => new OpenApp(icons.GetDisplayName(a.Name, a.Path), a.WorkingSetBytes, a.CpuPercent)),
    ];

    /// <summary>Uma leitura que falhou ou ainda não terminou é um dado que falta, não um erro na conversa.</summary>
    private static T? Result<T>(Task<T>? task)
        where T : class
    {
        if (task is { IsFaulted: true })
        {
            _ = task.Exception; // visto: quem precisa desse erro é a tela da própria leitura
        }

        return task is { IsCompletedSuccessfully: true } ? task.Result : null;
    }
}
