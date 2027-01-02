namespace Clarion.App.Services;

/// <summary>Roda um trabalho numa thread só dele, quando o Windows exige um tipo de thread que o pool não tem.</summary>
internal static class OffScreen
{
    /// <param name="name">Nome da thread, para achar num diagnóstico.</param>
    /// <param name="apartment">STA para o Explorer (Lixeira); MTA para o WMI.</param>
    /// <param name="work">O trabalho. O erro dele chega em quem espera.</param>
    public static Task<T> RunAsync<T>(string name, ApartmentState apartment, Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception error)
            {
                done.SetException(error);
            }
        })
        {
            IsBackground = true,
            Name = name,
            Priority = ThreadPriority.BelowNormal,
        };
        thread.SetApartmentState(apartment);
        thread.Start();
        return done.Task;
    }
}
