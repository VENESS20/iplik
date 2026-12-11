using System.Windows;
using System.Windows.Threading;
using Iplik.App.Infrastructure;
using Iplik.App.Services;
using Iplik.App.ViewModels;
using Iplik.App.Views;
using Iplik.Core.Settings;
using Iplik.Core.Writing;

namespace Iplik.App;

/// <summary>
/// Giriş noktası: tek örnek, ayarlar, tema, kasa seçimi, arka planda dizinleme, tepsi, genel kısayol.
/// Ana pencere kapatılınca yok edilir; uygulama tepside yaşamaya devam eder ("kapatınca tepside kal" açıksa).
/// </summary>
public partial class App : Application
{
    private SingleInstance? _single;
    private TrayIcon? _tray;
    private GlobalHotkey? _hotkey;
    private VaultSession? _session;
    private MainViewModel? _vm;
    private MainWindow? _window;
    private QuickCaptureWindow? _capture;
    private AppPaths _paths = AppPaths.Default();
    private IplikSettings _settings = new();
    private bool _exiting;

    /// <summary>Etkin tema renkleri.</summary>
    public Palette Palette { get; private set; } = Palette.Light;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Her pencerenin Windows başlık çubuğu temayı izlesin (koyu temada koyu başlık).
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => TitleBar.Apply((Window)sender, Palette.IsDark)));
        _single = SingleInstance.TryAcquire("Iplik");
        if (_single is null)
        {
            Shutdown();
            return;
        }

        ErrorLog.Path = _paths.ErrorLog;

        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            ErrorLog.Write("işlenmeyen", args.ExceptionObject as Exception ?? new Exception(args.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            ErrorLog.Write("gözlenmeyen görev", args.Exception);
            args.SetObserved();
        };

        _settings = IplikSettings.Load(_paths.SettingsFile, out string? warning);
        if (warning is not null)
        {
            ErrorLog.Write("ayarlar", new InvalidDataException(warning));
        }

        ApplyTheme();
        if (_settings.SoftwareRendering || Environment.GetEnvironmentVariable("IPLIK_YAZILIM_CIZIM") == "1")
        {
            // Düşük bellek kipi: ekran kartı sürücüsünün bellek yükü olmadan yazılımla çizim.
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }

        string? argVault = ArgValue(e.Args, "--kasa");
        string? vault = argVault ?? _settings.VaultPath;
        if (string.IsNullOrWhiteSpace(vault) || !Directory.Exists(vault))
        {
            vault = PickVault();
            if (vault is null)
            {
                ExitApp();
                return;
            }
        }

        if (argVault is null && !string.Equals(_settings.VaultPath, vault, StringComparison.OrdinalIgnoreCase))
        {
            _settings.VaultPath = vault;
            SaveSettings();
        }

        var ui = new WpfDispatcher(Dispatcher);
        _session = new VaultSession(vault, _paths, ui) { IsBusy = Fullscreen.IsActive };
        _vm = new MainViewModel(_session, _settings, ui, new DispatcherDebouncerFactory());
        _ = StartSessionAsync(_session, _settings.TrashRetentionDays);
        StartMeasurementIfRequested(e.Args);

        _tray = new TrayIcon(ShowMainWindow, ExitApp, new (string, Action)[]
        {
            ("Hızlı yakala", OnCaptureHotkey),
            ("Bugünün notu", () => { ShowMainWindow(); _vm.OpenToday(); }),
            ("Ayarlar…", () => OpenSettings(null)),
        });
        RegisterHotkey(showWarning: true);
        _single.Listen(() => Dispatcher.BeginInvoke(ShowMainWindow));
        SessionEnding += (_, _) => _vm?.SaveAll();

        if (!e.Args.Contains("--tepside", StringComparer.OrdinalIgnoreCase))
        {
            ShowMainWindow();
        }
    }

    private static async Task StartSessionAsync(VaultSession session, int retentionDays)
    {
        try
        {
            await session.StartAsync();
            await Task.Run(() => session.Writer.PurgeTrash(retentionDays));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("dizinleme", ex);
        }
    }

    /// <summary>Ana pencereyi gösterir (kapatılmışsa yeniden oluşturur).</summary>
    public void ShowMainWindow()
    {
        if (_vm is null || _exiting)
        {
            return;
        }

        if (_window is null)
        {
            _window = new MainWindow(_vm, this);
            _window.Closed += (_, _) =>
            {
                _vm.SaveAll();
                _window = null;
                if (_exiting)
                {
                    return;
                }

                if (!_settings.CloseToTray)
                {
                    ExitApp();
                    return;
                }

                // Tepside beklerken bellek izini küçült (pencere ve düzenleyici artık yok).
                Dispatcher.BeginInvoke(Memory.TrimForTray, DispatcherPriority.ContextIdle);
            };
            _window.Show();
        }

        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    // ------------------------------------------------------------------ ölçüm kipi

    private void StartMeasurementIfRequested(string[] args)
    {
        string? output = ArgValue(args, "--olcum");
        if (output is null || _session is null || _vm is null)
        {
            return;
        }

        int seconds = int.TryParse(ArgValue(args, "--olcum-sure"), out int s) ? s : 60;
        var run = new MeasurementRun(output, seconds);
        bool started = false;
        _session.SnapshotChanged += (snapshot, changes) =>
        {
            if (started || changes is not null)
            {
                return;
            }

            started = true;
            _ = run.RunAsync(() => _vm.Snapshot.Count, () => _vm.Snapshot.Stats, () => _window?.Close(), ExitApp);
        };
    }

    // ------------------------------------------------------------------ hızlı yakalama

    private void RegisterHotkey(bool showWarning)
    {
        _hotkey ??= new GlobalHotkey();
        _hotkey.Pressed -= OnCaptureHotkey;
        _hotkey.Pressed += OnCaptureHotkey;
        if (HotkeyGesture.TryParse(_settings.CaptureHotkey, out var gesture) && !_hotkey.Register(gesture!) && showWarning)
        {
            _tray?.ShowInfo("İplik", $"{_settings.CaptureHotkey} kısayolu başka bir program tarafından kullanılıyor. Ayarlardan değiştirebilirsiniz.");
        }
    }

    /// <summary>
    /// Genel kısayol: hızlı yakalama kutusu. Tam ekran oyun/sunum ön plandaysa kutu AÇILMAZ; isteğe bağlı olarak
    /// tepside kısa bildirim gösterilir.
    /// </summary>
    private void OnCaptureHotkey()
    {
        if (_vm is null || _exiting)
        {
            return;
        }

        if (Fullscreen.IsActive())
        {
            if (_settings.FullscreenNotify)
            {
                _tray?.ShowInfo("İplik", "Tam ekran uygulama açıkken hızlı yakalama kutusu açılmaz.");
            }

            return;
        }

        if (_capture is not null)
        {
            _capture.Activate();
            return;
        }

        string target = QuickCapture.TargetPath(_settings, DateTime.Now);
        _capture = new QuickCaptureWindow(Iplik.Core.Vault.VaultPath.NameOf(target), text => _vm.Capture(text));
        _capture.Closed += (_, _) => _capture = null;
        _capture.Show();
    }

    // ------------------------------------------------------------------ ayarlar

    /// <summary>Ayarlar penceresini açar; kaydedilirse ayarları hemen uygular.</summary>
    public void OpenSettings(Window? owner)
    {
        if (_session is null)
        {
            return;
        }

        var svm = new SettingsViewModel(_settings, _session.Root, SettingsViewModel.FindMcpExe());
        var window = new SettingsWindow(svm, ApplySettings, ChangeVault) { Owner = owner ?? _window };
        if (window.Owner is null)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        window.ShowDialog();
    }

    private bool ApplySettings(SettingsViewModel svm)
    {
        if (!svm.TryApply(_settings))
        {
            return false;
        }

        SaveSettings();
        ApplyTheme();
        _window?.ApplyEditorSettings();
        RegisterHotkey(showWarning: true);
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe is not null && exe.EndsWith("Iplik.exe", StringComparison.OrdinalIgnoreCase))
            {
                new StartupRegistration().Set(_settings.StartWithWindows, exe);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            ErrorLog.Write("Windows ile başlat", ex);
        }

        if (_vm is not null)
        {
            _vm.Status = "Ayarlar kaydedildi.";
        }

        return true;
    }

    private void ApplyTheme()
    {
        Palette = Palette.For(_settings.Theme);
        Palette.Apply(Resources);
        foreach (Window w in Windows)
        {
            TitleBar.Apply(w, Palette.IsDark);
        }
    }

    /// <summary>Kasa klasörü seçtirir; iptal edilirse null.</summary>
    public static string? PickVault()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "İplik: notlarınızın duracağı klasörü (kasa) seçin",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    /// <summary>Kasayı değiştirir: ayara yazar ve uygulamayı yeniden başlatır.</summary>
    public void ChangeVault()
    {
        string? vault = PickVault();
        if (vault is null)
        {
            return;
        }

        _settings.VaultPath = vault;
        SaveSettings();
        string? exe = Environment.ProcessPath;
        ExitApp();
        if (exe is not null && exe.EndsWith("Iplik.exe", StringComparison.OrdinalIgnoreCase))
        {
            System.Diagnostics.Process.Start(exe);
        }
    }

    public void ExitApp()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        try
        {
            _vm?.SaveAll();
            _session?.SaveCache();
            _capture?.Close();
            _window?.Close();
            _vm?.Dispose();
            _session?.Dispose();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("çıkış", ex);
        }

        _hotkey?.Dispose();
        _tray?.Dispose();
        _single?.Dispose();
        Shutdown();
    }

    private void SaveSettings()
    {
        try
        {
            _settings.Save(_paths.SettingsFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("ayar kaydı", ex);
        }
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ErrorLog.Write("arayüz", e.Exception);
        e.Handled = true;
        if (_vm is not null)
        {
            _vm.Status = "Beklenmeyen hata (ayrıntı hata.log'da): " + e.Exception.Message;
        }
    }

    private static string? ArgValue(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
