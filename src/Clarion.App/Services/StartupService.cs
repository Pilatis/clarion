using Microsoft.Win32;

namespace Clarion.App.Services;

/// <summary>Liga ou desliga o início junto com o Windows (chave Run do usuário).</summary>
public sealed class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Clarion";
    private const string LegacyValueName = "Limpador";

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null)
        {
            return;
        }

        // Nome antigo do app: some para não abrir duas vezes.
        key.DeleteValue(LegacyValueName, throwOnMissingValue: false);

        if (enabled && Environment.ProcessPath is { } path)
        {
            key.SetValue(ValueName, $"\"{path}\" --minimized");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
