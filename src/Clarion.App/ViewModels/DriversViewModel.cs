using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Clarion.Core.Drivers;

namespace Clarion.App.ViewModels;

/// <summary>Qual parte da lista aparece.</summary>
public enum DriverView
{
    Main,
    Attention,
    All,
}

/// <summary>Uma linha da lista de drivers, com textos e cores já decididos.</summary>
public sealed class DriverItem(DriverEntry entry, DateTime now)
{
    private static readonly CultureInfo s_ptBr = CultureInfo.GetCultureInfo("pt-BR");

    public DriverEntry Entry { get; } = entry;

    public string Name => Entry.Name;

    public string ClassName => Entry.ClassName;

    public string ClassKey => Entry.ClassKey;

    public string Glyph => GlyphFor(Entry.ClassKey);

    public string Maker => Entry.Manufacturer ?? Entry.Provider ?? "Fabricante não informado";

    public string VersionText => Entry.Version ?? "—";

    public string DateText => Entry.Date is { } date && Entry.Age != DriverAge.Windows ? date.ToString("dd/MM/yyyy", s_ptBr) : "—";

    public string Subtitle => Entry.Provider is { } provider && !string.Equals(provider, Maker, StringComparison.OrdinalIgnoreCase)
        ? $"{Maker} · driver da {provider}"
        : Maker;

    /// <summary>Idade em anos inteiros, ou null quando não faz sentido (drivers do Windows ou sem data).</summary>
    public int? Years => Entry.Date is { } date && Entry.Age is not DriverAge.Windows and not DriverAge.Unknown
        ? Math.Max(0, (int)((now - date).TotalDays / 365.25))
        : null;

    public string AgeText => Entry.Age switch
    {
        DriverAge.Windows => "Do Windows",
        DriverAge.Recent => "Em dia",
        DriverAge.Check => $"{Years} anos",
        DriverAge.Old => $"{Years} anos · antigo",
        _ => "Sem data",
    };

    /// <summary>Recent, Check, Old ou Neutral: a cor do selo de idade.</summary>
    public string AgeTone => Entry.Age switch
    {
        DriverAge.Recent => "Good",
        DriverAge.Check => "Check",
        DriverAge.Old => "Warn",
        _ => "Neutral",
    };

    public string StatusText => Entry.Health switch
    {
        DriverHealth.Missing => "Sem driver",
        DriverHealth.Disabled => "Desativado",
        DriverHealth.Problem => "Com problema",
        _ when Entry.IsSigned == false => "Sem assinatura",
        _ => "Funcionando",
    };

    public string StatusTone => Entry.Health switch
    {
        DriverHealth.Missing or DriverHealth.Problem => "Bad",
        DriverHealth.Disabled => "Neutral",
        _ when Entry.IsSigned == false => "Warn",
        _ => "Good",
    };

    public bool NeedsAttention => Entry.NeedsAttention;

    public string UpdateLabel => Entry.Update.Label;

    /// <summary>O que fazer, em uma ou duas frases.</summary>
    public string Advice
    {
        get
        {
            var text = Entry.Health switch
            {
                DriverHealth.Missing => "O Windows não achou um driver para este dispositivo, então ele não funciona. Procure em Atualizações opcionais do Windows Update ou no site do fabricante.",
                DriverHealth.Disabled => "Este dispositivo foi desativado. Para ligar de novo, abra o Gerenciador de Dispositivos, clique com o botão direito nele e escolha Habilitar.",
                DriverHealth.Problem => $"{Entry.ProblemText} Reiniciar o PC resolve muitas vezes; se continuar, instale o driver mais novo.",
                _ => Entry.Age switch
                {
                    DriverAge.Old => $"Este driver é de {Entry.Date:yyyy}. Os fabricantes costumam lançar versões com correções, segurança e desempenho melhores; vale atualizar.",
                    DriverAge.Check => $"Tem {Years} anos. Não é urgente, mas vale conferir se saiu versão nova.",
                    DriverAge.Recent => "Está em dia. Nada a fazer.",
                    DriverAge.Windows => "Vem com o próprio Windows e é atualizado pelo Windows Update. Não precisa fazer nada.",
                    _ => "O Windows não informou a data deste driver.",
                },
            };

            return Entry.IsSigned == false
                ? text + " Ele também não tem assinatura digital, então não dá para confirmar quem fez: prefira a versão do site do fabricante."
                : text;
        }
    }

    public string Report() => string.Join(Environment.NewLine,
    [
        Name,
        $"Tipo: {ClassName}",
        $"Fabricante: {Maker}",
        $"Fornecedor do driver: {Entry.Provider ?? "—"}",
        $"Versão: {VersionText}",
        $"Data: {DateText}",
        $"Situação: {StatusText}{(Entry.ProblemText is { } p ? $" ({p})" : string.Empty)}",
        $"Assinado por: {Entry.Signer ?? (Entry.IsSigned == false ? "sem assinatura" : "—")}",
        $"Arquivo INF: {Entry.InfName ?? "—"}",
        $"ID de hardware: {Entry.HardwareId ?? "—"}",
        $"ID do dispositivo: {Entry.DeviceId}",
    ]);

    public static string GlyphFor(string classKey) => classKey switch
    {
        "DISPLAY" or "MONITOR" => "\uE7F4",
        "NET" => "\uE701",
        "MEDIA" or "AUDIOENDPOINT" => "\uE767",
        "BLUETOOTH" => "\uE702",
        "CAMERA" or "IMAGE" => "\uE722",
        "PRINTER" or "PRINTQUEUE" => "\uE749",
        "HIDCLASS" or "KEYBOARD" => "\uE765",
        "MOUSE" => "\uE962",
        "BIOMETRIC" => "\uE928",
        "DISKDRIVE" or "SCSIADAPTER" or "HDC" or "VOLUME" => "\uEDA2",
        "USB" => "\uE88E",
        "BATTERY" => "\uE83F",
        "PROCESSOR" => "\uE950",
        "FIRMWARE" => "\uE950",
        "WPD" => "\uE8EA",
        "SECURITYDEVICES" => "\uE72E",
        _ => "\uE772",
    };
}

/// <summary>Um filtro por tipo de dispositivo.</summary>
public sealed partial class DriverClassChoice(string? key, string name, int count) : ObservableObject
{
    public string? Key { get; } = key;

    public string Name { get; } = name;

    public int Count { get; } = count;

    public string SizeText => Count.ToString(CultureInfo.CurrentCulture);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// Página de drivers: mostra o que está instalado, aponta antigos e com problema, e leva ao lugar certo
/// para atualizar. Nunca instala, troca ou remove driver nenhum.
/// </summary>
public sealed partial class DriversViewModel : ObservableObject
{
    private readonly IDriverSource _source;
    private List<DriverItem> _all = [];
    private DriverClassChoice? _classFilter;

    public DriversViewModel(IDriverSource source)
    {
        _source = source;
        var view = CollectionViewSource.GetDefaultView(Items);
        view.Filter = Matches;
        ItemsView = view;
    }

    public ObservableCollection<DriverItem> Items { get; } = [];

    public ICollectionView ItemsView { get; }

    public ObservableCollection<DriverClassChoice> Classes { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool Loaded { get; set; }

    [ObservableProperty]
    public partial string LoadingText { get; set; } = "Lendo os drivers do Windows...";

    [ObservableProperty]
    public partial DriverView View { get; set; } = DriverView.Main;

    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DriverSummary Summary { get; set; } = new(0, 0, 0, 0, 0, 0, 0, 0);

    [ObservableProperty]
    public partial string Headline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HeadlineDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Mood { get; set; } = "Searching";

    [ObservableProperty]
    public partial string? ComputerText { get; set; }

    [ObservableProperty]
    public partial UpdateSource? ComputerSupport { get; set; }

    [ObservableProperty]
    public partial DriverItem? Details { get; set; }

    [ObservableProperty]
    public partial string ListCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsListEmpty { get; set; }

    [ObservableProperty]
    public partial string? StatusText { get; set; }

    public bool HasComputerSupport => ComputerSupport is not null;

    partial void OnComputerSupportChanged(UpdateSource? value) => OnPropertyChanged(nameof(HasComputerSupport));

    partial void OnViewChanged(DriverView value) => RefreshList();

    partial void OnSearchChanged(string value) => RefreshList();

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
            var now = DateTime.Now;

            // O WMI roda numa thread própria (MTA), longe da tela: a animação de carregamento nunca para.
            LoadingText = "Identificando o computador...";
            var computer = await RunOffUi(_source.ReadComputer);
            LoadingText = "Lendo os drivers instalados...";
            var drivers = await RunOffUi(_source.ReadDrivers);
            LoadingText = "Conferindo dispositivos com problema...";
            var problems = await RunOffUi(_source.ReadProblems);
            LoadingText = "Organizando a lista...";
            var entries = await RunOffUi(() => DriverInventory.Build(drivers, problems, computer, now));

            _all = [.. entries.Select(e => new DriverItem(e, now))];
            Summary = DriverInventory.Summarize(entries);
            ComputerText = string.Join(' ', new[] { computer.Manufacturer, computer.Model }.Where(t => !string.IsNullOrWhiteSpace(t)));
            ComputerSupport = DriverInventory.ComputerSupport(computer);
            BuildHeadline();
            BuildClasses();

            // Deixa a tela desenhar antes de montar a lista.
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            Loaded = true;

            // Com problema? Já abre mostrando o que precisa de atenção.
            if (Summary.Problems > 0 && View == DriverView.Main)
            {
                View = DriverView.Attention;
            }

            RefreshList();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void SelectClass(DriverClassChoice? choice)
    {
        foreach (var c in Classes)
        {
            c.IsSelected = ReferenceEquals(c, choice);
        }

        _classFilter = choice?.Key is null ? null : choice;
        RefreshList();
    }

    [RelayCommand]
    private void ShowDetails(DriverItem? item) => Details = item;

    [RelayCommand]
    private void CloseDetails() => Details = null;

    [RelayCommand]
    private static void OpenUpdate(DriverItem? item)
    {
        if (item is not null)
        {
            Open(item.Entry.Update.Url);
        }
    }

    [RelayCommand]
    private void OpenComputerSupport()
    {
        if (ComputerSupport is { } support)
        {
            Open(support.Url);
        }
    }

    [RelayCommand]
    private static void OpenWindowsUpdate() => Open("ms-settings:windowsupdate-optionalupdates");

    [RelayCommand]
    private static void OpenDeviceManager() => Open("devmgmt.msc");

    [RelayCommand]
    private void CopyDetails(DriverItem? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            Clipboard.SetText(item.Report());
            StatusText = null;
            StatusText = "Informações copiadas. Dá para colar numa busca ou mandar para o suporte.";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // A área de transferência estava ocupada por outro programa.
        }
    }

    [RelayCommand]
    private void CopyReport()
    {
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture, $"Relatório de drivers do Clarion · {DateTime.Now:dd/MM/yyyy HH:mm}");
        if (!string.IsNullOrEmpty(ComputerText))
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"Computador: {ComputerText}");
        }

        builder.AppendLine(CultureInfo.InvariantCulture, $"{Summary.Total} drivers · {Summary.Attention} precisam de atenção · {Summary.Problems} com problema · {Summary.Old} antigos");
        foreach (var item in _all.Where(i => i.Entry.IsMain))
        {
            builder.AppendLine();
            builder.AppendLine(item.Report());
        }

        try
        {
            Clipboard.SetText(builder.ToString());
            StatusText = null;
            StatusText = "Relatório dos drivers principais copiado.";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Área de transferência ocupada.
        }
    }

    [RelayCommand]
    private void DismissStatus() => StatusText = null;

    private static Task<T> RunOffUi<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Clarion: drivers",
            Priority = ThreadPriority.BelowNormal,
        };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return done.Task;
    }

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Sem programa associado: não há o que fazer.
        }
    }

    private void BuildHeadline()
    {
        var s = Summary;
        if (s.Total == 0)
        {
            Headline = "Não consegui ler os drivers";
            HeadlineDetail = "O Windows não respondeu agora. Tente atualizar daqui a pouco ou abra o Gerenciador de Dispositivos.";
            Mood = "Worried";
            return;
        }

        if (s.Problems > 0)
        {
            Headline = s.Problems == 1 ? "1 dispositivo está com problema" : $"{s.Problems} dispositivos estão com problema";
            HeadlineDetail = "Eles aparecem primeiro na lista, com o que fazer em cada um.";
            Mood = "Worried";
        }
        else if (s.Attention > 0)
        {
            Headline = s.Attention == 1 ? "1 driver merece atenção" : $"{s.Attention} drivers merecem atenção";
            HeadlineDetail = "Tudo está funcionando, mas alguns drivers são antigos ou sem assinatura. Atualizar costuma trazer correções e mais desempenho.";
            Mood = "Pointing";
        }
        else
        {
            Headline = "Seus drivers estão em dia";
            HeadlineDetail = "Nenhum dispositivo com problema e nenhum driver de fabricante antigo.";
            Mood = "Celebrating";
        }
    }

    private void BuildClasses()
    {
        Classes.Clear();
        var all = new DriverClassChoice(null, "Todos os tipos", 0) { IsSelected = true };
        Classes.Add(all);
        foreach (var group in _all.Where(i => i.Entry.IsMain)
                     .GroupBy(i => i.ClassName)
                     .OrderBy(g => DriverClasses.Order(g.First().ClassKey))
                     .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            Classes.Add(new DriverClassChoice(group.Key, group.Key, group.Count()));
        }

        _classFilter = null;
    }

    private void RefreshList()
    {
        Items.Clear();
        foreach (var item in _all.Where(Visible))
        {
            Items.Add(item);
        }

        ItemsView.Refresh();
        var count = Items.Count;
        IsListEmpty = Loaded && count == 0;
        ListCountText = View switch
        {
            DriverView.Attention => count == 1 ? "1 precisa de atenção" : $"{count} precisam de atenção",
            DriverView.All => $"{count} de {_all.Count} drivers, incluindo os internos do sistema",
            _ => $"{count} dispositivos principais",
        };
    }

    private bool Visible(DriverItem item)
    {
        var inView = View switch
        {
            DriverView.Attention => item.NeedsAttention,
            DriverView.All => true,
            _ => item.Entry.IsMain,
        };
        return inView && (_classFilter is null || item.ClassName == _classFilter.Key);
    }

    private bool Matches(object obj)
    {
        if (string.IsNullOrWhiteSpace(Search) || obj is not DriverItem item)
        {
            return true;
        }

        var text = Search.Trim();
        return item.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || item.Maker.Contains(text, StringComparison.CurrentCultureIgnoreCase)
            || item.ClassName.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }
}
