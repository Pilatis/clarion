using Clarion.App.Services;

namespace Clarion.App.Services.Connection;

/// <summary>Deixa um app sem internet por um tempo, sem fechar nada.</summary>
public interface IInternetPause
{
    /// <summary>O firewall do Windows está ligado; sem ele a pausa não funciona.</summary>
    bool IsAvailable { get; }

    Task<bool> PauseAsync(IReadOnlyList<string> programs);

    Task<bool> ResumeAsync(IReadOnlyList<string> programs);

    /// <summary>Solta todos os apps pausados pelo Clarion, inclusive de uma vez anterior.</summary>
    Task ResumeAllAsync();
}

/// <summary>
/// Usa regras do Firewall do Windows, todas com o mesmo nome. Ao mudar uma regra, o Windows
/// confere de novo as conexões já abertas, então um download em andamento também para.
/// </summary>
public sealed class InternetPause : IInternetPause
{
    /// <summary>O desinstalador também procura as regras por este nome.</summary>
    public const string RuleName = "Clarion - internet pausada";

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(20);

    public bool IsAvailable
    {
        get
        {
            try
            {
                if (Type.GetTypeFromProgID("HNetCfg.FwPolicy2") is not { } type || Activator.CreateInstance(type) is not { } instance)
                {
                    return false;
                }

                dynamic policy = instance;
                var active = (int)policy.CurrentProfileTypes;
                foreach (var profile in new[] { 1, 2, 4 })
                {
                    if ((active & profile) != 0 && !(bool)policy.FirewallEnabled(profile))
                    {
                        return false;
                    }
                }

                return true;
            }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidCastException
                                              or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                return false;
            }
        }
    }

    public async Task<bool> PauseAsync(IReadOnlyList<string> programs)
    {
        ArgumentNullException.ThrowIfNull(programs);
        foreach (var program in programs)
        {
            foreach (var direction in new[] { "out", "in" })
            {
                if (!await RunAsync("add", "rule", $"name={RuleName}", $"dir={direction}", $"program={program}", "action=block", "enable=yes", "profile=any").ConfigureAwait(false))
                {
                    await ResumeAsync(programs).ConfigureAwait(false);
                    return false;
                }
            }
        }

        return programs.Count > 0;
    }

    public async Task<bool> ResumeAsync(IReadOnlyList<string> programs)
    {
        ArgumentNullException.ThrowIfNull(programs);
        var ok = true;
        foreach (var program in programs)
        {
            ok &= await RunAsync("delete", "rule", $"name={RuleName}", $"program={program}").ConfigureAwait(false);
        }

        return ok;
    }

    public Task ResumeAllAsync() => RunAsync("delete", "rule", $"name={RuleName}");

    private static async Task<bool> RunAsync(params string[] arguments) =>
        (await SystemCommand.RunAsync("netsh.exe", ["advfirewall", "firewall", .. arguments], s_limit).ConfigureAwait(false)).Ok;
}
