using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using ShowMode.Core;
using ShowMode.Windows;

namespace ShowMode.App;

/// <summary>Everything the window needs, built once at startup.</summary>
public sealed class Services
{
    public required string DataDir { get; init; }
    public required FileLog Log { get; init; }
    public required ICommandRunner Commands { get; init; }
    public required SnapshotStore Store { get; init; }
    public required ShowEngine Engine { get; init; }
    public required AppSettingsStore SettingsStore { get; init; }
    public required string Version { get; init; }
    public required string ShortVersion { get; init; }
    public required bool DryRun { get; init; }
    public required bool SelfTest { get; init; }
}

public partial class App : Application
{
    private Mutex? _singleInstance;
    private FileLog? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Global\ShowMode.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Show Mode is already open.", "Show Mode", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ShowMode");
        _log = new FileLog(Path.Combine(dataDir, "logs"));

        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) =>
            _log.Error("FATAL unhandled exception; the app is closing.", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            _log.Error("Unobserved background exception.", a.Exception);
            a.SetObserved();
        };

        var args = e.Args.Select(a => a.ToLowerInvariant()).ToArray();
        var dryRun = args.Contains("--dry-run");
        var selfTest = args.Contains("--selftest");

        // InformationalVersion is "0.1.0+<git commit>", set by build.sh.
        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        var shortVersion = v is null ? "?" : $"{v.Major}.{v.Minor}";

        _log.Info(SystemInfo.SessionHeader(version, dryRun, e.Args));

        var commands = new ProcessCommandRunner(_log);
        var store = new SnapshotStore(dataDir);
        var services = new Services
        {
            DataDir = dataDir,
            Log = _log,
            Commands = commands,
            Store = store,
            Engine = new ShowEngine(Catalog.Create(commands, _log), store, _log, dryRun, version),
            SettingsStore = new AppSettingsStore(dataDir, _log),
            Version = version,
            ShortVersion = shortVersion,
            DryRun = dryRun,
            SelfTest = selfTest,
        };

        MainWindow = new MainWindow(services);
        MainWindow.Show();
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Unhandled error in the window.", e.Exception);
        e.Handled = true; // never leave the UI dead
        MessageBox.Show(
            $"Something went wrong:\n\n{e.Exception.Message}\n\nIt has been logged. Settings already applied stay as they are; the status banner shows what's in effect.",
            "Show Mode", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info("=== SESSION END ===");
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
