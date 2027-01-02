using Clarion.Core.Settings;

namespace Clarion.App.Services;

/// <summary>
/// Guarda as preferências atuais e salva a cada mudança. Arrastar um controle muda o valor dezenas
/// de vezes por segundo: a gravação espera a pessoa parar. Pode ser usado de qualquer thread.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private static readonly TimeSpan s_settle = TimeSpan.FromMilliseconds(400);

    private readonly ISettingsStore _store;
    private readonly ITimer _save;
    private readonly Lock _gate = new();
    private bool _pending;

    public SettingsService(ISettingsStore store, TimeProvider time)
    {
        _store = store;
        Current = store.Load();
        _save = time.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public AppSettings Current { get; private set; }

    public event EventHandler<AppSettings>? Changed;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        AppSettings updated;
        lock (_gate)
        {
            updated = change(Current);
            if (updated == Current)
            {
                return;
            }

            Current = updated;
            _pending = true;
            _save.Change(s_settle, Timeout.InfiniteTimeSpan);
        }

        Changed?.Invoke(this, updated);
    }

    public void Dispose()
    {
        _save.Dispose();
        Flush();
    }

    private void Flush()
    {
        lock (_gate)
        {
            if (!_pending)
            {
                return;
            }

            try
            {
                _store.Save(Current);
                _pending = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Disco cheio ou arquivo preso: a escolha vale até fechar, e a próxima mudança tenta de novo.
            }
        }
    }
}
