using System.Windows;
using System.Windows.Threading;
using AccentHold.Configuration;
using AccentHold.UI;

namespace AccentHold;

public partial class App : Application
{
    private const string InstanceName = @"Local\AccentHold.SingleInstance";

    private Mutex? _instance;
    private SettingsFile? _settings;
    private Engine? _engine;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
        {
            // Leaves quietly rather than through the crash dialog of Windows.
            ErrorLog.Write(failure.ExceptionObject as Exception);
            Environment.Exit(1);
        };
        // The demo types nothing, and so may run next to the real thing.
        var isDemo = e.Args.Contains("--demo");
        if (!isDemo && !IsOnlyInstance())
        {
            Shutdown();
            return;
        }

        _settings = new SettingsFile();
        var popup = new AccentPopup();
        if (isDemo)
        {
            Demo.Run(popup, _settings.Current.Scale, Shutdown);
            return;
        }
        _engine = new Engine(popup, () => _settings.Current);
        _tray = new TrayIcon(_settings, isEnabled => _engine.IsEnabled = isEnabled, Shutdown);
        // Only from here on is an error in the interface worth surviving.
        DispatcherUnhandledException += (_, failure) =>
        {
            ErrorLog.Write(failure.Exception);
            failure.Handled = true;
        };
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            popup.Prepare(_settings.Current.Accents.VariantsOf('e'));
            _engine.Prepare();
        });
    }

    private bool IsOnlyInstance()
    {
        try
        {
            _instance = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
            return isFirst;
        }
        // The other one runs as administrator.
        catch (UnauthorizedAccessException) { return false; }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _engine?.Dispose();
        _tray?.Dispose();
        _settings?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
