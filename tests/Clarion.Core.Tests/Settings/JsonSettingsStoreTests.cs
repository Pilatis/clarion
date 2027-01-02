using Clarion.Core.IO;
using Clarion.Core.Memory;
using Clarion.Core.Settings;

namespace Clarion.Core.Tests.Settings;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "clarion-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_directory, "settings.json");

    [Fact]
    public void Sem_arquivo_retorna_o_padrao()
    {
        var settings = new JsonSettingsStore(FilePath).Load();

        Assert.False(settings.AutoCleanEnabled);
        Assert.Equal(80, settings.ThresholdPercent);
    }

    [Fact]
    public void Arquivo_antigo_sem_as_opcoes_novas_fica_sempre_ligado()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, """{ "StartWithWindows": false, "MinimizeToTray": true }""");

        var settings = new JsonSettingsStore(FilePath).Load();

        // O app vê que a migração ainda não rodou e liga o início com o Windows uma vez.
        Assert.False(settings.AlwaysOnDefaultsApplied);
        Assert.False(settings.TrayShowsMemory);
        Assert.True(new AppSettings().StartWithWindows);
    }

    [Fact]
    public void Salva_e_carrega_as_preferencias()
    {
        var store = new JsonSettingsStore(FilePath);
        var original = new AppSettings
        {
            AutoCleanEnabled = true,
            ThresholdPercent = 75,
            MemoryTargets = MemoryCleanTargets.All,
            ExcludedProcesses = ["obs64"],
        };

        store.Save(original);
        var loaded = store.Load();

        Assert.True(loaded.AutoCleanEnabled);
        Assert.Equal(75, loaded.ThresholdPercent);
        Assert.Equal(MemoryCleanTargets.All, loaded.MemoryTargets);
        Assert.Equal(["obs64"], loaded.ExcludedProcesses);
    }

    [Fact]
    public void Arquivo_corrompido_volta_ao_padrao()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, "{ isso não é json");

        var settings = new JsonSettingsStore(FilePath).Load();

        Assert.Equal(new AppSettings().ThresholdPercent, settings.ThresholdPercent);
        Assert.True(File.Exists(FilePath + SafeFile.BrokenExtension)); // dá para recuperar à mão
    }

    [Fact]
    public void Limite_fora_da_faixa_e_corrigido_na_politica()
    {
        var policy = new AppSettings { ThresholdPercent = 150, CooldownMinutes = 0 }.ToPolicy();

        Assert.Equal(98, policy.ThresholdPercent);
        Assert.Equal(TimeSpan.FromMinutes(1), policy.Cooldown);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
