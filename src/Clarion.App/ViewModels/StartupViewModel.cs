using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.App.Services;
using Clarion.Core.Startup;

namespace Clarion.App.ViewModels;

/// <summary>Um programa da lista de inicialização, com a chave para ligar ou desligar.</summary>
public sealed partial class StartupItem : ObservableObject
{
    private readonly Func<StartupItem, bool, bool> _apply;
    private bool _silent;

    public StartupItem(StartupEntry entry, string displayName, ImageSource? icon, bool canChange, Func<StartupItem, bool, bool> apply)
    {
        Entry = entry;
        DisplayName = displayName;
        Icon = icon;
        CanChange = canChange;
        _apply = apply;
        _silent = true;
        IsEnabled = entry.IsEnabled;
        _silent = false;
    }

    public StartupEntry Entry { get; private set; }

    public string DisplayName { get; }

    public ImageSource? Icon { get; }

    public bool HasIcon => Icon is not null;

    public string Initial => DisplayName.Length > 0 ? DisplayName[..1].ToUpperInvariant() : "?";

    public bool CanChange { get; }

    public string SourceText => Entry.SourceText;

    public string Command => Entry.Command;

    public string StateText => IsEnabled ? "Abre com o Windows" : "Desligado";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    public partial bool IsEnabled { get; set; }

    partial void OnIsEnabledChanged(bool value)
    {
        if (_silent)
        {
            return;
        }

        if (_apply(this, value))
        {
            Entry = Entry with { IsEnabled = value };
        }
        else
        {
            // Não deu (sem permissão): volta a chave para o estado real.
            _silent = true;
            IsEnabled = !value;
            _silent = false;
        }
    }
}

/// <summary>Programas que abrem junto com o Windows.</summary>
public sealed partial class StartupViewModel(IStartupPrograms programs, AppIconService icons, ElevationService elevation) : ObservableObject
{
    public ObservableCollection<StartupItem> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int EnabledCount { get; set; }

    [ObservableProperty]
    public partial bool ShowAdminHint { get; set; }

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    public bool IsAdministrator => elevation.IsAdministrator;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var entries = await Task.Run(() => programs.List()
                .Select(e => (Entry: e, Name: NiceName(e), Icon: icons.GetIcon(e.ExecutablePath)))
                .OrderByDescending(x => x.Entry.IsEnabled)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList());

            Items.Clear();
            foreach (var (entry, name, icon) in entries)
            {
                var canChange = !entry.NeedsAdministrator || elevation.IsAdministrator;
                Items.Add(new StartupItem(entry, name, icon, canChange, Apply));
            }

            ShowAdminHint = !elevation.IsAdministrator && Items.Any(i => !i.CanChange);
            UpdateSummary();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private static void OpenLocation(StartupItem? item)
    {
        if (item?.Entry.ExecutablePath is { } path && System.IO.File.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();
        }
    }

    [RelayCommand]
    private void RestartAsAdministrator() => elevation.RestartAsAdministrator("inicializacao");

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    private bool Apply(StartupItem item, bool enabled)
    {
        var ok = programs.SetEnabled(item.Entry, enabled);
        StatusText = null;
        StatusIsError = !ok;
        StatusText = ok
            ? enabled
                ? $"{item.DisplayName} volta a abrir com o Windows."
                : $"{item.DisplayName} não abre mais com o Windows. Vale a partir da próxima vez que ligar o PC."
            : $"Não deu para mudar {item.DisplayName}. Ele é de todos os usuários e precisa de permissão de administrador.";
        if (ok)
        {
            // O resumo usa o novo estado; o item já terá mudado quando isto rodar de novo.
            EnabledCount += enabled ? 1 : -1;
            Summary = SummaryFor(EnabledCount, Items.Count);
        }

        return ok;
    }

    private void UpdateSummary()
    {
        EnabledCount = Items.Count(i => i.IsEnabled);
        Summary = SummaryFor(EnabledCount, Items.Count);
    }

    private static string SummaryFor(int enabled, int total) => total == 0
        ? "Nenhum programa configurado para abrir com o Windows"
        : $"{enabled} de {total} programas abrem com o Windows";

    private string NiceName(StartupEntry entry)
    {
        var name = icons.GetDisplayName(entry.Name, entry.ExecutablePath);
        return string.IsNullOrWhiteSpace(name) ? entry.Name : name;
    }
}
