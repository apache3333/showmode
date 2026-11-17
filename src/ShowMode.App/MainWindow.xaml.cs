using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ShowMode.Core;
using ShowMode.Windows;

namespace ShowMode.App;

public sealed record ResultRow(string Id, string Icon, Brush IconBrush, string Name, string Reason, Brush ReasonBrush, string? Note, bool CanFix)
{
    public Visibility NoteVisibility => string.IsNullOrEmpty(Note) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility FixVisibility => CanFix ? Visibility.Visible : Visibility.Collapsed;
}

public sealed record CheckRow(string Name, string Text, Brush Brush, Brush TextBrush);
public sealed record ManualItem(string Text, string ButtonText, string? Target)
{
    public bool CanOpen => Target is not null;
}
public sealed record LogRow(string Text, Brush Brush);

public partial class MainWindow : Window
{
    private const string WifiId = "network.wifi";
    private readonly Services _s;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly List<ResultRow> _results = [];
    private bool _busy;
    private bool _refreshing;
    private bool _initialising = true;
    private bool _resultsPinned;        // keep the last run's results on screen until something changes
    private string? _lastSignature;     // to log status changes once, not every 5 seconds
    private int _generation;            // bumped by every action, so a refresh that started before it is discarded

    private static Brush B(string key) => (Brush)Application.Current.Resources[key];

    public MainWindow(Services services)
    {
        _s = services;
        InitializeComponent();
        Title = $"Show Mode v{_s.ShortVersion}{(_s.DryRun ? "   [DRY RUN: nothing will be changed]" : "")}";
        FooterText.Text = $"Show Mode {_s.Version}   ·   data: {_s.DataDir}";

        _settings = _s.SettingsStore.Load();
        WifiCheck.IsChecked = _settings.TurnOffWifi;
        ManualList.ItemsSource = ManualItems();

        foreach (var e in _s.Log.Recent.TakeLast(20)) AddLog(e);
        _s.Log.Written += e => Dispatcher.BeginInvoke(() => AddLog(e));

        _timer.Tick += async (_, _) => await RefreshAsync(logDetails: false);
        Loaded += OnLoaded;
        _initialising = false;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await RefreshAsync(logDetails: true);
        _timer.Start();
        if (_s.SelfTest) await RunSelfTestAsync();
    }

    // ------------------------------------------------------------------ status

    private IReadOnlySet<string> EnabledOptional =>
        WifiCheck.IsChecked == true ? new HashSet<string> { WifiId } : new HashSet<string>();

    private async Task RefreshAsync(bool logDetails)
    {
        if (_busy || _refreshing) return;
        _refreshing = true;
        var generation = _generation;
        try
        {
            var (status, checks) = await Task.Run(() => (_s.Engine.GetStatus(logDetails), Checks.RunAll()));
            if (_busy || generation != _generation) return; // an action started meanwhile; this result is stale
            ShowStatus(status);
            ShowChecks(checks);

            var signature = status.State + "|" + string.Join(",", status.Items.Where(i => i.Result == ItemResult.Failed).Select(i => i.Id))
                            + "|" + string.Join(",", checks.Select(c => c.State));
            if (signature != _lastSignature)
            {
                if (_lastSignature is not null) _resultsPinned = false;
                _lastSignature = signature;
                _s.Log.Info($"Status: {status.State}. {status.Message} Checks: {string.Join("; ", checks.Select(c => $"{c.Name}: {c.Text}"))}");
            }
            if (!_resultsPinned) ShowVerifyResults(status);
        }
        catch (Exception ex)
        {
            _s.Log.Error("Status refresh failed.", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ShowStatus(StatusReport status)
    {
        var dry = _s.DryRun ? "   ·   DRY RUN: nothing will be changed" : "";
        switch (status.State)
        {
            case ShowState.Show:
                Banner.Background = B("ShowGreen");
                BannerTitle.Text = "SHOW MODE";
                BannerText.Text = $"All {status.Items.Count} settings verified at {DateTime.Now:HH:mm:ss}{dry}";
                KeepAwake.On();
                break;
            case ShowState.Attention:
                Banner.Background = B("Attention");
                BannerTitle.Text = "SHOW MODE – ATTENTION";
                BannerText.Text = $"{status.Message} See the red items below.{dry}";
                KeepAwake.On();
                break;
            default:
                Banner.Background = B("NormalGrey");
                BannerTitle.Text = "NORMAL";
                BannerText.Text = $"Show Mode is off. Your usual settings are in effect.{dry}";
                KeepAwake.Off();
                break;
        }
    }

    private void ShowVerifyResults(StatusReport status)
    {
        _results.Clear();
        if (status.State == ShowState.Normal)
        {
            ResultsHeading.Text = "WHAT ENTER SHOW MODE WILL CHANGE";
            foreach (var s in _s.Engine.Selected(EnabledOptional))
                _results.Add(new ResultRow(s.Id, "•", B("Dim"), s.DisplayName, s.ShowValueText, B("Dim"), s.Note, false));
        }
        else
        {
            ResultsHeading.Text = $"SETTINGS (checked {DateTime.Now:HH:mm:ss})";
            foreach (var i in status.Items) _results.Add(Row(i, canFix: true));
        }
        ResultsList.ItemsSource = null;
        ResultsList.ItemsSource = _results;
    }

    private ResultRow Row(ItemReport i, bool canFix)
    {
        var note = _s.Engine.Settings.FirstOrDefault(s => s.Id == i.Id)?.Note;
        return i.Result switch
        {
            ItemResult.Ok => new ResultRow(i.Id, "✔", B("Good"), i.DisplayName, i.Reason, B("Text"), note, false),
            ItemResult.Skipped => new ResultRow(i.Id, "⚠", B("Warn"), i.DisplayName, i.Reason, B("Warn"), note, false),
            _ => new ResultRow(i.Id, "✖", B("Bad"), i.DisplayName, i.Reason, B("Bad"), note, canFix && !_s.DryRun),
        };
    }

    private void ShowChecks(IReadOnlyList<CheckResult> checks)
    {
        ChecksList.ItemsSource = checks.Select(c =>
        {
            var brush = c.State switch { CheckState.Good => B("Good"), CheckState.Bad => B("Bad"), CheckState.Warning => B("Warn"), _ => B("Dim") };
            return new CheckRow(c.Name, c.Text, brush, c.State == CheckState.Good || c.State == CheckState.Info ? B("Text") : brush);
        }).ToList();
    }

    // ------------------------------------------------------------------ running things

    private void SetBusy(bool busy, string text = "")
    {
        _busy = busy;
        _generation++;
        EnterButton.IsEnabled = BackButton.IsEnabled = VerifyButton.IsEnabled = ExportButton.IsEnabled = SettingsButton.IsEnabled = !busy;
        WifiCheck.IsEnabled = !busy;
        Busy.Visibility = BusyText.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BusyText.Text = text;
    }

    /// <summary>Runs a slow operation off the UI thread, showing each item's result as it lands.</summary>
    private async Task<RunReport?> RunAsync(string busyText, string heading, Func<IProgress<ItemReport>, RunReport> work)
    {
        SetBusy(true, busyText);
        _results.Clear();
        ResultsHeading.Text = heading;
        ResultsList.ItemsSource = null;
        var progress = new Progress<ItemReport>(r =>
        {
            _results.Add(Row(r, canFix: false));
            ResultsList.ItemsSource = null;
            ResultsList.ItemsSource = _results;
        });
        try
        {
            var report = await Task.Run(() => work(progress));
            _resultsPinned = true;
            return report;
        }
        catch (Exception ex)
        {
            _s.Log.Error($"{heading} stopped with an error.", ex);
            MessageBox.Show(this, $"{heading} stopped with an error:\n\n{ex.Message}\n\nIt has been logged.", "Show Mode",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
        finally
        {
            SetBusy(false);
            await WaitForRefreshThenRefresh();
        }
    }

    /// <summary>After an action, show fresh status even if a (now stale) refresh is still finishing.</summary>
    private async Task WaitForRefreshThenRefresh()
    {
        while (_refreshing) await Task.Delay(100);
        await RefreshAsync(logDetails: true);
    }

    private async void Enter_Click(object sender, RoutedEventArgs e)
    {
        var optional = EnabledOptional;
        var report = await RunAsync("Entering Show Mode…", "ENTER SHOW MODE: RESULTS", p => _s.Engine.EnterShowMode(optional, p));
        if (report?.Outcome == RunOutcome.Aborted)
            MessageBox.Show(this, report.Message, "Show Mode", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private async void Back_Click(object sender, RoutedEventArgs e)
    {
        var sure = MessageBox.Show(this,
            "Put every setting back to how it was before Show Mode?\n\nOnly do this after the show.",
            "Back to Normal", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (sure != MessageBoxResult.Yes) return;

        var report = await RunAsync("Going back to normal…", "BACK TO NORMAL: RESULTS", p => _s.Engine.BackToNormal(p));
        if (report is null) return;

        if (report.Outcome == RunOutcome.NoSnapshot)
        {
            var defaults = MessageBox.Show(this,
                report.Message + "\n\n" +
                "Restore Windows defaults instead? This will:\n" +
                "  • switch to the Balanced power plan and delete the Show Mode plan\n" +
                "  • turn hibernation back on and set power mode to Balanced\n" +
                "  • allow Windows to power-manage USB ports again\n" +
                "  • restore the Windows sound scheme and notification banners\n" +
                "  • un-pause Windows Update and turn Wi-Fi back on\n\n" +
                "Your own sleep and screen timeouts can't be recovered without the snapshot. Check them afterwards in Settings > System > Power.",
                "Restore Windows defaults?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (defaults == MessageBoxResult.Yes)
                report = await RunAsync("Restoring Windows defaults…", "RESTORE WINDOWS DEFAULTS: RESULTS", p => _s.Engine.RestoreWindowsDefaults(p));
        }
        else if (report is { AllOk: false })
        {
            MessageBox.Show(this,
                $"{report.FailedCount} setting(s) did not go back. The snapshot has been kept, so you can press Back to Normal again to retry.\n\nIf it keeps failing, press Export diagnostics.",
                "Back to Normal", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void Fix_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not string id) return;
        await RunAsync($"Fixing {id}…", "FIX: RESULT", p => _s.Engine.Fix(id, p));
    }

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        _resultsPinned = false;
        await RefreshAsync(logDetails: true);
    }

    // ------------------------------------------------------------------ self-test

    private async Task RunSelfTestAsync()
    {
        if (_s.DryRun)
        {
            MessageBox.Show(this, "The self-test changes settings, so it can't run together with --dry-run.", "Self-test");
            return;
        }
        var go = MessageBox.Show(this,
            "The self-test will:\n\n" +
            "  1. record every setting\n" +
            "  2. enter Show Mode and check it (Wi-Fi goes off for a few seconds)\n" +
            "  3. go back to normal\n" +
            "  4. check everything is exactly as it was\n\n" +
            "It takes about a minute and writes a report to your Desktop. Run it now?",
            "Self-test", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (go != MessageBoxResult.Yes) return;

        _s.Log.Info("=== SELF-TEST ===");
        SetBusy(true, "Self-test running…");
        try
        {
            var header = SystemInfo.SessionHeader(_s.Version, false, ["--selftest"]).Replace("SESSION START", "SELF-TEST REPORT");
            var power = new PowerApi(_s.Commands);
            var result = await Task.Run(() => SelfTest.Run(_s.Engine, _s.Store, header, () => new Dictionary<string, string>
            {
                ["power-plans"] = string.Join("; ", power.ListSchemes().Select(g => $"{power.FriendlyName(g)} {g}")),
            }));
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                $"showmode-selftest-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            File.WriteAllText(path, result.Report);
            _s.Log.Write(result.Passed ? LogLevel.Ok : LogLevel.Error, $"Self-test {(result.Passed ? "PASSED" : "FAILED")}. Report: {path}\n{result.Report}");
            MessageBox.Show(this, $"Self-test {(result.Passed ? "PASSED" : "FAILED")}.\n\nReport saved to:\n{path}", "Self-test",
                MessageBoxButton.OK, result.Passed ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            _s.Log.Error("Self-test stopped with an error.", ex);
            MessageBox.Show(this, $"The self-test stopped with an error:\n\n{ex.Message}\n\nIf the banner shows SHOW MODE, press Back to Normal.", "Self-test",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
            await WaitForRefreshThenRefresh();
        }
    }

    // ------------------------------------------------------------------ footer, launch, checklist, log

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true, "Writing diagnostics…");
        try
        {
            var path = await Task.Run(() => SystemInfo.ExportDiagnostics(_s.DataDir, _s.Engine, _s.Commands, _s.Log));
            MessageBox.Show(this, $"Diagnostics saved to:\n{path}", "Export diagnostics");
        }
        catch (Exception ex)
        {
            _s.Log.Error("Export diagnostics failed.", ex);
            MessageBox.Show(this, $"Couldn't write diagnostics:\n{ex.Message}", "Export diagnostics", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void OpenSettings()
    {
        var dlg = new SettingsWindow(_settings) { Owner = this };
        if (dlg.ShowDialog() == true) SaveSettings();
    }

    private void SaveSettings()
    {
        try { _s.SettingsStore.Save(_settings); }
        catch (Exception ex)
        {
            _s.Log.Error("Couldn't save settings.", ex);
            MessageBox.Show(this, $"Couldn't save settings:\n{ex.Message}", "Show Mode", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LaunchQlc_Click(object sender, RoutedEventArgs e) =>
        Launch("QLC+", () => _settings.QlcPath, p => _settings.QlcPath = p, Launcher.FindQlc,
            exe => Launcher.StartQlc(exe, _settings.QlcWorkspace, _settings.QlcOperateMode, _s.Log));

    private void LaunchMultiplay_Click(object sender, RoutedEventArgs e) =>
        Launch("Multiplay", () => _settings.MultiplayPath, p => _settings.MultiplayPath = p, Launcher.FindMultiplay,
            exe => Launcher.StartMultiplay(exe, _settings.MultiplayShowFile, _s.Log));

    private void Launch(string name, Func<string?> get, Action<string> set, Func<string?> find, Action<string> start)
    {
        var exe = get();
        if (!File.Exists(exe))
        {
            exe = find();
            if (exe is null)
            {
                MessageBox.Show(this, $"Couldn't find {name}. Choose where it is in Settings.", name);
                OpenSettings();
                return;
            }
            _s.Log.Info($"Found {name} at {exe}");
            set(exe);
            SaveSettings();
        }
        try { start(exe); }
        catch (Exception ex)
        {
            _s.Log.Error($"Couldn't start {name}.", ex);
            MessageBox.Show(this, $"Couldn't start {name}:\n{ex.Message}", name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Wifi_Changed(object sender, RoutedEventArgs e)
    {
        if (_initialising) return;
        _settings.TurnOffWifi = WifiCheck.IsChecked == true;
        SaveSettings();
        _ = RefreshAsync(logDetails: false);
    }

    private static List<ManualItem> ManualItems()
    {
        var vantage = Launcher.FindLenovoVantage();
        var intel = Launcher.FindIntelGraphics();
        return
        [
            new("Presence sensing off: \"Turn off my screen when I leave\", \"Dim my screen when I look away\", \"Wake my device when I approach\".",
                "Open", "ms-settings:privacy-presencesensing"),
            new("Screen and sleep: check nothing is set to dim or turn off the screen based on presence.", "Open", "ms-settings:powersleep"),
            new("Sign-in options: \"If you've been away, when should Windows require you to sign in again?\" → Never.", "Open", "ms-settings:signinoptions"),
            new("Do Not Disturb on.", "Open", "ms-settings:notifications"),
            new(vantage is null
                    ? "Lenovo Vantage (not installed): thermal mode Performance, Zero Touch Lock off."
                    : "Lenovo Vantage: thermal mode Performance, Zero Touch Lock off.",
                "Open", vantage),
            new(intel is null
                    ? "Intel Graphics Software (not found): content-adaptive brightness and panel self-refresh off."
                    : "Intel Graphics Software: content-adaptive brightness and panel self-refresh off.",
                "Open", intel),
            new("Close other apps that make sound (browser, Teams, Discord…).", "Task Manager", "taskmgr.exe"),
        ];
    }

    private void ManualOpen_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not ManualItem { Target: { } target }) return;
        try { Launcher.Open(target, _s.Log); }
        catch (Exception ex)
        {
            _s.Log.Error($"Couldn't open {target}.", ex);
            MessageBox.Show(this, $"Couldn't open it:\n{ex.Message}", "Show Mode", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private readonly List<LogRow> _logRows = [];

    private void AddLog(LogEntry e)
    {
        var brush = e.Level switch { LogLevel.Ok => B("Good"), LogLevel.Warn => B("Warn"), LogLevel.Error => B("Bad"), _ => B("Dim") };
        var firstLine = e.Message.Split('\n')[0];
        _logRows.Add(new LogRow($"{e.Time:HH:mm:ss}  {firstLine}", brush));
        while (_logRows.Count > 20) _logRows.RemoveAt(0);
        LogList.ItemsSource = null;
        LogList.ItemsSource = _logRows;
    }
}
