using Limpador.Core.Settings;

namespace Limpador.App.Services;

/// <summary>Guarda as preferências atuais e salva a cada mudança.</summary>
public sealed class SettingsService(ISettingsStore store)
{
    public AppSettings Current { get; private set; } = store.Load();

    public event EventHandler<AppSettings>? Changed;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var updated = change(Current);
        if (updated == Current)
        {
            return;
        }

        Current = updated;
        store.Save(updated);
        Changed?.Invoke(this, updated);
    }
}
