using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Clarion.App.Services;
using Clarion.App.Services.Connection;
using Clarion.App.Services.Hardware;
using Clarion.App.Services.Slowness;
using Clarion.App.ViewModels;
using Clarion.App.Views;
using Clarion.Core.Cleaning;
using Clarion.Core.Formatting;
using Clarion.Core.Hardware;
using Clarion.Core.IO;
using Clarion.Core.Memory;
using Clarion.Core.Network;
using Clarion.Core.Platform;
using Clarion.Core.DiskUsage;
using Clarion.Core.History;
using Clarion.Core.Processes;
using Clarion.Core.QuickActions;
using Clarion.Core.Startup;
using Clarion.Core.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Clarion.App;

public partial class App : Application
{
    private const string InstanceName = "Clarion.SingleInstance";
    private const string ActivateEventName = "Clarion.Activate";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateEvent;
    private ServiceProvider? _services;
    private MainWindow? _window;
    private static readonly ErrorLog s_log = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clarion", "erros.log"), TimeProvider.System);

    /// <summary>Um erro que se repete avisa a pessoa uma vez, não a cada volta do relógio.</summary>
    private static readonly TimeSpan s_quiet = TimeSpan.FromMinutes(10);

    private bool _warning;
    private DateTime _warned;

    /// <summary>true quando o usuário escolheu sair (e não só fechar a janela).</summary>
    public static bool ExitRequested { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        // Erros fora da tela: sem isto, o app fecharia (ou uma tarefa sumiria) sem deixar pista.
        AppDomain.CurrentDomain.UnhandledException += (_, error) => Log(error.ExceptionObject as Exception ?? new InvalidOperationException("Erro desconhecido"));
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, error) =>
        {
            Log(error.Exception);
            error.SetObserved();
        };

        try
        {
            Open(e.Args);
        }
        catch (Exception error)
        {
            // Sem janela, ficar aberto só deixaria um Clarion invisível impedindo o próximo de abrir.
            Log(error);
            MessageBox.Show(
                $"O Clarion não conseguiu abrir.\n\n{error.Message}\n\nO erro foi guardado em {s_log.FilePath}",
                "Clarion",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ExitRequested = true;
            Shutdown(1);
        }
    }

    private void Open(string[] args)
    {
        var startPage = ReadArgument(args, "--page");
        var startMinimized = args.Contains(AdminLaunch.MinimizedArgument);

        // Sempre como administrador: sem permissão, passa a vez para uma cópia elevada e fecha.
        if (AdminStart.TryHandOff(args, InstanceName, ActivateEventName))
        {
            Shutdown();
            return;
        }

        // Pedido do desinstalador: devolve a rede ao que era e fecha, sem mostrar nada.
        if (args.Contains(NetworkCleanup.UndoAllArgument))
        {
            Task.Run(() => NetworkCleanup.UndoAllAsync(new ConnectionStore(Path.Combine(DataFolder, "conexao.json")), new NetworkChanges(), new InternetPause()))
                .Wait(TimeSpan.FromMinutes(2));
            Shutdown();
            return;
        }

        if (!AcquireSingleInstance(waitForPrevious: startPage is not null))
        {
            Shutdown();
            return;
        }

        _services = ConfigureServices();

        var settings = _services.GetRequiredService<SettingsService>();
        var theme = _services.GetRequiredService<ThemeService>();
        theme.Apply(settings.Current.Theme);

        // Regrava as entradas de inicialização com o caminho atual (e troca a chave Run antiga
        // pela tarefa do Agendador quando o Clarion já está em Arquivos de Programas).
        var startup = _services.GetRequiredService<StartupService>();
        Attempt(() => startup.SetOpenWithoutPrompt(settings.Current.OpenWithoutPrompt));
        Attempt(() => ApplyAlwaysOn(settings, startup));

        var monitor = _services.GetRequiredService<MemoryMonitor>();
        Attempt(() => _services.GetRequiredService<AutoCleanService>());
        Attempt(monitor.Start);

        var main = _services.GetRequiredService<MainViewModel>();
        _window = new MainWindow(main) { HideOnClose = settings.Current.MinimizeToTray };
        Attempt(() => theme.Attach(_window));
        MainWindow = _window;
        settings.Changed += (_, s) => _window.HideOnClose = s.MinimizeToTray;
        _window.Closed += (_, _) =>
        {
            // Só chega aqui quando a janela fecha de verdade (sem bandeja ou ao sair).
            ExitRequested = true;
            Shutdown();
        };

        Attempt(() => SetUpTray(main, monitor, theme, settings));

        if (startPage is not null)
        {
            main.Navigate(startPage);
        }

        if (!startMinimized)
        {
            ShowWindow();

            // Primeira vez (ou primeira depois de atualizar): a Clari se apresenta.
            if (!settings.Current.TourSeen && startPage is null)
            {
                _window.ContentRendered += async (_, _) =>
                {
                    await Task.Delay(700);
                    main.Tour.Start();
                };
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Ninguém fica sem internet por um botão que não está mais na tela.
        if (_services?.GetService<IInternetPause>() is { } pause)
        {
            Attempt(() => Task.Run(pause.ResumeAllAsync).Wait(TimeSpan.FromSeconds(8)));
        }

        Attempt(() => _services?.Dispose());
        _activateEvent?.Dispose();
        if (_instanceMutex is not null)
        {
            _instanceMutex.ReleaseMutex();
            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }

    /// <summary>
    /// O app se chamava "Limpador". Na primeira vez como Clarion, traz as preferências e o
    /// histórico da pasta antiga para a nova (a antiga fica intacta).
    /// </summary>
    private static void MigrateLegacyData(string dataFolder)
    {
        var legacy = Path.Combine(Path.GetDirectoryName(dataFolder)!, "Limpador");
        if (Directory.Exists(dataFolder) || !Directory.Exists(legacy))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(dataFolder);
            foreach (var file in Directory.EnumerateFiles(legacy, "*.json"))
            {
                File.Copy(file, Path.Combine(dataFolder, Path.GetFileName(file)), overwrite: false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem a migração o app só começa com as preferências padrão.
        }
    }

    private static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clarion");

    internal static ServiceProvider ConfigureServices()
    {
        var dataFolder = DataFolder;
        MigrateLegacyData(dataFolder);
        var services = new ServiceCollection();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IFileSystem, PhysicalFileSystem>();
        services.AddSingleton<IKnownFolders, WindowsKnownFolders>();
        services.AddSingleton<IProcessInspector, ProcessInspector>();
        services.AddSingleton<IElevation, WindowsElevation>();
        services.AddSingleton<IRecycleBin, WindowsRecycleBin>();
        services.AddSingleton<IMemoryInfo, WindowsMemoryInfo>();
        services.AddSingleton<IMemoryOptimizer, WindowsMemoryOptimizer>();
        services.AddSingleton<IProcessSource, WindowsProcessSource>();
        services.AddSingleton<IProcessActions, WindowsProcessActions>();
        services.AddSingleton<ICpuTimesSource, WindowsCpuTimesSource>();
        services.AddSingleton<CpuMeter>();
        services.AddSingleton(sp => new ProcessUsageTracker(sp.GetRequiredService<IProcessSource>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISettingsStore>(_ => new JsonSettingsStore(Path.Combine(dataFolder, "settings.json")));

        services.AddSingleton<CleanupCatalog>();
        services.AddSingleton<CleanupScanner>();
        services.AddSingleton<CleanupExecutor>();
        services.AddSingleton<DiskUsageScanner>();
        services.AddSingleton(_ => new CleanupHistory(Path.Combine(dataFolder, "history.json")));
        services.AddSingleton(sp => new RemovalGuard(
        [
            sp.GetRequiredService<IKnownFolders>().WindowsDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        ]));
        services.AddSingleton(sp => new MemoryMonitor(sp.GetRequiredService<IMemoryInfo>(), sp.GetRequiredService<TimeProvider>(), TimeSpan.FromSeconds(1)));
        services.AddSingleton<MemoryCleaner>();
        services.AddSingleton<AutoCleanService>();

        services.AddSingleton<SettingsService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<StartupService>();
        services.AddSingleton<ElevationService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<TrayService>();
        services.AddSingleton<AppIconService>();
        services.AddSingleton<UsageService>();
        services.AddSingleton<FileRecycler>();
        services.AddSingleton<IStartupPrograms, WindowsStartupPrograms>();

        services.AddSingleton<Clarion.Core.Security.IAntivirusSource, DefenderSource>();
        services.AddSingleton<IRiskScanner, RiskScanner>();
        services.AddSingleton<ProtectionService>();
        services.AddSingleton<ProtectionViewModel>();

        services.AddSingleton(_ => new ConnectionStore(Path.Combine(dataFolder, "conexao.json")));
        services.AddSingleton<IConnectionProbe, ConnectionProbe>();
        services.AddSingleton<INetworkChanges, NetworkChanges>();
        services.AddSingleton<IInternetPause, InternetPause>();
        services.AddSingleton<IAppTrafficSource, AppTrafficSource>();
        services.AddSingleton<IStablePing, StablePing>();
        services.AddSingleton<ConnectionMonitor>();
        services.AddSingleton<ConnectionViewModel>();

        services.AddSingleton(_ => new HardwareStore(Path.Combine(dataFolder, "saude.json")));
        services.AddSingleton<ProcessorHeat>();
        services.AddSingleton<IHardwareProbe, HardwareProbe>();
        services.AddSingleton<HardwareMonitor>();
        services.AddSingleton<HardwareViewModel>();

        services.AddSingleton<CleanupViewModel>();
        services.AddSingleton<MemoryViewModel>();
        services.AddSingleton<ISlownessProbe, SlownessProbe>();
        services.AddSingleton<SlownessViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<AnalyticsViewModel>();
        services.AddSingleton<ProcessesViewModel>();
        services.AddSingleton<LargeFilesViewModel>();
        services.AddSingleton<Clarion.Core.Duplicates.IFileReader, Clarion.Core.Duplicates.PhysicalFileReader>();
        services.AddSingleton(sp => new Clarion.Core.Duplicates.DuplicateFinder(
            sp.GetRequiredService<IFileSystem>(),
            sp.GetRequiredService<Clarion.Core.Duplicates.IFileReader>(),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
        services.AddSingleton<DuplicatesViewModel>();
        services.AddSingleton<Clarion.Core.Programs.IInstalledPrograms, WindowsInstalledPrograms>();
        services.AddSingleton<ProgramUninstaller>();
        services.AddSingleton<Clarion.Core.Programs.LeftoverFinder>();
        services.AddSingleton<ProgramsViewModel>();
        services.AddSingleton<Clarion.Core.Drivers.IDriverSource, WmiDriverSource>();
        services.AddSingleton<DriversViewModel>();
        services.AddSingleton<StartupViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<UpdateService>();
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<PcReader>();
        services.AddSingleton<MainViewModel>();

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// O Clarion fica sempre rodando para medir: abre com o Windows e continua na bandeja ao
    /// fechar. Quem instalou antes disso ganha os dois ligados uma vez. Se a pessoa desligou o
    /// Clarion na lista de inicialização do Windows, isso vale e a opção do Clarion acompanha.
    /// </summary>
    private static void ApplyAlwaysOn(SettingsService settings, StartupService startup)
    {
        if (!settings.Current.AlwaysOnDefaultsApplied)
        {
            settings.Update(s => s with { StartWithWindows = true, MinimizeToTray = true, AlwaysOnDefaultsApplied = true });
        }

        if (settings.Current.StartWithWindows && StartupService.IsDisabledByWindows())
        {
            settings.Update(s => s with { StartWithWindows = false });
            return; // fica na lista do Windows, desligado, para dar para ligar por lá também
        }

        startup.SetEnabled(settings.Current.StartWithWindows);
    }

    private void SetUpTray(MainViewModel main, MemoryMonitor monitor, ThemeService theme, SettingsService settings)
    {
        var memory = main.Memory;
        var tray = _services!.GetRequiredService<TrayService>();
        tray.OpenRequested += (_, _) => ShowWindow();
        tray.CleanMemoryRequested += async (_, _) => await memory.CleanNowCommand.ExecuteAsync(null);
        tray.QuickCleanRequested += async (_, _) =>
        {
            ShowWindow();
            await main.QuickCleanAsync();
        };
        tray.PaletteRequested += (_, _) =>
        {
            ShowWindow();
            main.OpenPaletteCommand.Execute(null);
        };
        tray.ExitRequested += (_, _) =>
        {
            ExitRequested = true;
            tray.Hide();
            Shutdown();
        };

        monitor.SampleTaken += (_, snapshot) => Dispatcher.BeginInvoke(() =>
            tray.Update(
                snapshot.UsedPercent,
                theme.IsDark,
                settings.Current.TrayShowsMemory,
                $"Clarion · memória {snapshot.UsedPercent:0}% ({ByteSize.Format(snapshot.UsedBytes)} de {ByteSize.Format(snapshot.TotalBytes)})"));

        tray.SetShowsMemory(settings.Current.TrayShowsMemory);
        settings.Changed += (_, s) => Dispatcher.BeginInvoke(() => tray.SetShowsMemory(s.TrayShowsMemory));

        memory.AutoCleaned += (_, result) =>
        {
            if (settings.Current.NotifyOnClean && result.FreedBytes > 0)
            {
                tray.Notify("Memória liberada", $"{ByteSize.Format(result.FreedBytes)} liberados automaticamente.");
            }
        };

        // O ícone primeiro: é por ele que se volta ao app. Depois, cada vigia por conta própria.
        tray.Show();
        Attempt(() => SetUpAlerts(main, monitor, settings, tray));
        Attempt(() => SetUpScheduledScan(main, settings, tray));
        Attempt(PreloadDrivers);
        Attempt(() => SetUpProtection(main, tray));
        Attempt(() => SetUpConnection(main, settings, tray));
        Attempt(() => SetUpHardware(main, tray));
        Attempt(() => SetUpUpdates(main, tray));
    }

    /// <summary>Procura versão nova 2 minutos depois de abrir e a cada 6 horas (de fato, uma vez por dia).</summary>
    private void SetUpUpdates(MainViewModel main, TrayService tray)
    {
        UpdateService.CleanOldDownloads();
        var updates = _services!.GetRequiredService<UpdateViewModel>();
        updates.Found += (_, update) => tray.Notify(
            $"Clarion {update.Version.ToString(3)} disponível",
            "Clique para ver o que mudou e atualizar.",
            () =>
            {
                ShowWindow();
                main.Navigate("configuracoes");
            });

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(6);
            await updates.CheckInBackgroundAsync();
        };
        timer.Start();
    }

    /// <summary>A vigia da proteção: avisa pela bandeja e abre a página certa no clique.</summary>
    private void SetUpProtection(MainViewModel main, TrayService tray)
    {
        var protection = _services!.GetRequiredService<ProtectionService>();
        protection.AlertRaised += (_, alert) => tray.Notify(alert.Title, alert.Message, () =>
        {
            ShowWindow();
            main.Navigate(alert.Page);
        });
        protection.Start();
    }

    /// <summary>Acompanha a saúde das peças e avisa pela bandeja antes de um disco parar.</summary>
    private void SetUpHardware(MainViewModel main, TrayService tray)
    {
        var monitor = _services!.GetRequiredService<HardwareMonitor>();
        monitor.AlertRaised += (_, alert) => Dispatcher.BeginInvoke(() => tray.Notify(alert.Title, alert.Message, () =>
        {
            ShowWindow();
            main.Hardware.OpenCommand.Execute(null);
        }));
        monitor.Failed += (_, error) => Log(error);
        monitor.Start();
    }

    /// <summary>Acompanha a internet: avisa quedas pela bandeja e, antes disso, arruma o que ficou pela metade.</summary>
    private void SetUpConnection(MainViewModel main, SettingsService settings, TrayService tray)
    {
        var monitor = _services!.GetRequiredService<ConnectionMonitor>();
        var store = _services!.GetRequiredService<ConnectionStore>();
        var changes = _services!.GetRequiredService<INetworkChanges>();
        var pause = _services!.GetRequiredService<IInternetPause>();

        monitor.Failed += (_, error) => Log(error);

        void Tell(string title, string message, ConnectionTab tab) => Dispatcher.BeginInvoke(() => tray.Notify(title, message, () =>
        {
            ShowWindow();
            main.Connection.Tab = tab;
            main.Navigate("conexao");
        }));

        monitor.WentDown += (_, cause) =>
        {
            if (settings.Current.NotifyDrops)
            {
                Tell("A internet caiu", $"{ConnectionText.Explain(cause)}. Clique para reparar.", ConnectionTab.Now);
            }
        };
        monitor.CameBack += (_, drop) =>
        {
            // Queda curtinha já foi avisada: repetir só incomoda.
            if (settings.Current.NotifyDrops && drop.Duration >= TimeSpan.FromSeconds(30))
            {
                Tell("A internet voltou", $"Ficou fora por {ConnectionText.HowLong(drop.Duration)}. {ConnectionText.Explain(drop.Cause)}.", ConnectionTab.History);
            }
        };
        main.Connection.Finished += (_, message) =>
        {
            if (_window is not { IsActive: true })
            {
                Tell("Conexão", message, ConnectionTab.Now);
            }
        };

        Task.Run(async () =>
        {
            try
            {
                await NetworkCleanup.RecoverAsync(store, changes, pause);
            }
            catch (Exception error)
            {
                Log(error);
            }

            monitor.Start();
        });
    }

    /// <summary>Lê os drivers em segundo plano pouco depois de abrir, para a página já abrir pronta.</summary>
    private void PreloadDrivers()
    {
        var drivers = _services!.GetRequiredService<DriversViewModel>();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(40) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!drivers.Loaded && drivers.RefreshCommand.CanExecute(null))
            {
                drivers.RefreshCommand.Execute(null);
            }
        };
        timer.Start();
    }

    /// <summary>
    /// Análise automática do lixo no horário escolhido. Só analisa: a Clari avisa quanto achou e
    /// a limpeza continua dependendo do clique (e da confirmação) da pessoa.
    /// </summary>
    private void SetUpScheduledScan(MainViewModel main, SettingsService settings, TrayService tray)
    {
        var cleanup = _services!.GetRequiredService<CleanupViewModel>();
        var running = false;

        async Task CheckAsync()
        {
            var current = settings.Current;
            if (!current.ScanScheduleEnabled || running)
            {
                return;
            }

            var now = DateTime.Now;
            if (current.LastScheduledScan is null)
            {
                // Ponto de partida: a primeira análise fica para o próximo horário marcado.
                settings.Update(s => s with { LastScheduledScan = now });
                return;
            }

            if (!current.ToScanSchedule().IsDue(now, current.LastScheduledScan) || cleanup.IsBusy)
            {
                return;
            }

            running = true;
            try
            {
                settings.Update(s => s with { LastScheduledScan = now });
                await cleanup.AnalyzeCommand.ExecuteAsync(null);
                var found = cleanup.FoundBytes;
                if (found >= current.ScanNotifyMinMegabytes * 1024L * 1024L)
                {
                    tray.Notify(
                        $"A Clari achou {ByteSize.Format(found)} de lixo",
                        $"Fiz a análise {(current.ScanFrequency == Clarion.Core.Schedule.ScanFrequency.Daily ? "de hoje" : "da semana")}. Quer limpar? Clique para ver a lista; nada é apagado sem o seu sim.",
                        () =>
                        {
                            ShowWindow();
                            main.Navigate("limpeza");
                        });
                }
            }
            finally
            {
                running = false;
            }
        }

        // Espera o PC acalmar depois de ligar e confere a cada 5 minutos.
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromMinutes(5);
            await CheckAsync();
        };
        timer.Start();
    }

    /// <summary>Avisos do Windows quando a memória fica alta por um tempo ou o disco do sistema quase enche.</summary>
    private void SetUpAlerts(MainViewModel main, MemoryMonitor monitor, SettingsService settings, TrayService tray)
    {
        var alerts = new UsageAlerts();
        var time = _services!.GetRequiredService<TimeProvider>();

        void Show(UsageAlert alert, string page) => tray.Notify(alert.Title, alert.Message, () =>
        {
            ShowWindow();
            main.Navigate(page);
        });

        monitor.SampleTaken += (_, snapshot) => Dispatcher.BeginInvoke(() =>
        {
            if (settings.Current.AlertsEnabled && alerts.OnMemory(snapshot.UsedPercent, time.GetUtcNow()) is { } alert)
            {
                Show(alert, "memoria");
            }
        });

        void CheckDisk()
        {
            if (!settings.Current.AlertsEnabled)
            {
                return;
            }

            try
            {
                var root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
                var drive = new DriveInfo(root);
                if (alerts.OnDisk(drive.Name.TrimEnd('\\'), drive.AvailableFreeSpace, drive.TotalSize, time.GetUtcNow()) is { } alert)
                {
                    Show(alert, "limpeza");
                }
            }
            catch (IOException)
            {
                // Unidade indisponível: tenta de novo na próxima volta.
            }
        }

        // Primeira checagem um minuto depois de abrir, depois a cada 30 minutos.
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += (_, _) =>
        {
            timer.Interval = TimeSpan.FromMinutes(30);
            CheckDisk();
        };
        timer.Start();
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    /// <summary>
    /// Garante uma única instância. Se já houver uma, pede para ela aparecer e sai.
    /// Ao reiniciar como administrador, espera a instância anterior fechar.
    /// </summary>
    private bool AcquireSingleInstance(bool waitForPrevious)
    {
        _instanceMutex = MutexAcl.Create(initiallyOwned: false, InstanceName, out _, AdminStart.MutexAccess());
        bool acquired;
        try
        {
            acquired = _instanceMutex.WaitOne(waitForPrevious ? TimeSpan.FromSeconds(5) : TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (!acquired)
        {
            _instanceMutex.Dispose();
            _instanceMutex = null;
            if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var existing))
            {
                existing.Set();
                existing.Dispose();
            }

            return false;
        }

        _activateEvent = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, ActivateEventName, out _, AdminStart.EventAccess());
        var thread = new Thread(() =>
        {
            while (_activateEvent.WaitOne())
            {
                Dispatcher.BeginInvoke(ShowWindow);
            }
        })
        {
            IsBackground = true,
            Name = "Clarion.Activate",
        };
        thread.Start();
        return true;
    }

    private static string? ReadArgument(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log(e.Exception);
        e.Handled = true;
        if (_warning || _window is not { IsVisible: true } || DateTime.UtcNow - _warned < s_quiet)
        {
            return; // um aviso por vez, e nunca no meio de outra coisa que a pessoa está fazendo
        }

        _warning = true;
        MessageBox.Show(
            "Algo deu errado. O erro foi registrado e o app vai continuar funcionando.",
            "Clarion",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        _warning = false;
        _warned = DateTime.UtcNow;
    }

    /// <summary>Faz uma parte opcional da abertura. Se falhar, fica registrado e o resto do app abre.</summary>
    private static void Attempt(Action part)
    {
        try
        {
            part();
        }
        catch (Exception error)
        {
            Log(error);
        }
    }

    private static void Log(Exception error) => s_log.Add(error);
}
