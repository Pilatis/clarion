namespace Clarion.App.Services.Connection;

/// <summary>Pede ao Wi-Fi para não procurar outras redes, que é o que costuma dar picos no ping.</summary>
public interface IStablePing : IDisposable
{
    bool IsOn { get; }

    /// <summary>Liga, ou reforça se o Wi-Fi reconectou. Falso se o driver não aceitou ou não há Wi-Fi.</summary>
    bool TurnOn(AdapterInfo? adapter);

    void TurnOff();
}

/// <summary>Mantém o acesso ao Wi-Fi aberto enquanto está ligado: se o Clarion fechar, o Windows volta ao normal sozinho.</summary>
public sealed class StablePing : IStablePing
{
    private readonly Lock _gate = new();
    private WlanApi? _wlan;
    private Guid _adapter;

    public bool IsOn { get; private set; }

    public bool TurnOn(AdapterInfo? adapter)
    {
        lock (_gate)
        {
            if (adapter is not { IsWifi: true } || !Guid.TryParse(adapter.Id, out var id))
            {
                return false;
            }

            _wlan ??= WlanApi.Open();
            _adapter = id;
            IsOn = _wlan is not null && _wlan.IsConnected(id) && _wlan.SetStablePing(id, on: true);
            return IsOn;
        }
    }

    public void TurnOff()
    {
        lock (_gate)
        {
            if (_wlan is null)
            {
                return;
            }

            if (IsOn)
            {
                _wlan.SetStablePing(_adapter, on: false);
            }

            IsOn = false;
            _wlan.Dispose();
            _wlan = null;
        }
    }

    public void Dispose() => TurnOff();
}
