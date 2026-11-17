using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;
using ShowMode.Core;

namespace ShowMode.Windows.Settings;

/// <summary>
/// #14 Windows sounds off: the "No Sounds" scheme, and every event's sound blanked, so no
/// ding or chime can go out through the PA. Each value's type, or the fact that it didn't exist,
/// is saved and put back exactly. The probe found both REG_SZ and REG_EXPAND_SZ values, plus
/// two events with no value at all.
/// </summary>
public sealed class SystemSoundsSetting(ILog log) : ISetting
{
    private const string SchemesPath = @"AppEvents\Schemes";
    private const string AppsPath = @"AppEvents\Schemes\Apps";

    public string Id => "sounds.scheme";
    public string DisplayName => "Windows sounds";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "No sounds";

    private sealed record State(RegValue Scheme, SortedDictionary<string, RegValue> Events);

    public string Read()
    {
        using var schemes = Registry.CurrentUser.OpenSubKey(SchemesPath);
        var events = new SortedDictionary<string, RegValue>(StringComparer.Ordinal);
        foreach (var path in CurrentKeys())
        {
            using var k = Registry.CurrentUser.OpenSubKey(path);
            events[path] = RegValue.Read(k, "");
        }
        return JsonSerializer.Serialize(new State(RegValue.Read(schemes, ""), events));
    }

    public void Apply()
    {
        log.Info($"> registry HKCU\\{SchemesPath} (Default) = .None, and blank every .Current under HKCU\\{AppsPath}");
        using (var schemes = Registry.CurrentUser.CreateSubKey(SchemesPath))
            schemes.SetValue("", ".None", RegistryValueKind.String);
        foreach (var path in CurrentKeys())
        {
            using var k = Registry.CurrentUser.CreateSubKey(path);
            var existing = RegValue.Read(k, "");
            if (existing.Exists && existing.Data == "") continue;
            k.SetValue("", "", existing.Kind == nameof(RegistryValueKind.ExpandString) ? RegistryValueKind.ExpandString : RegistryValueKind.String);
        }
    }

    public bool IsShowState(string current)
    {
        var s = JsonSerializer.Deserialize<State>(current)!;
        return s.Scheme.Data == ".None" && s.Events.Values.All(v => !v.Exists || string.IsNullOrEmpty(v.Data));
    }

    public void Restore(string saved)
    {
        var s = JsonSerializer.Deserialize<State>(saved)!;
        log.Info($"> registry: restore HKCU\\{SchemesPath} (Default) = {s.Scheme} and {s.Events.Count} .Current values");
        using (var schemes = Registry.CurrentUser.CreateSubKey(SchemesPath))
            s.Scheme.WriteTo(schemes, "");
        foreach (var (path, value) in s.Events)
        {
            using var k = Registry.CurrentUser.CreateSubKey(path);
            value.WriteTo(k, "");
        }
    }

    /// <summary>
    /// Compares only the events the snapshot holds: a snapshot from an older version (or from before
    /// an app registered new sounds) can list fewer events than exist now.
    /// </summary>
    public bool IsRestored(string saved, string current)
    {
        var want = JsonSerializer.Deserialize<State>(saved)!;
        var now = JsonSerializer.Deserialize<State>(current)!;
        var events = new Dictionary<string, RegValue>(now.Events, StringComparer.OrdinalIgnoreCase);
        return now.Scheme == want.Scheme
               && want.Events.All(kv => events.TryGetValue(kv.Key, out var v) && v == kv.Value);
    }

    /// <summary>Windows default: the "Windows Default" scheme, each event set from its own .Default sound.</summary>
    public string? WindowsDefault
    {
        get
        {
            var events = new SortedDictionary<string, RegValue>(StringComparer.Ordinal);
            foreach (var path in CurrentKeys())
            {
                using var def = Registry.CurrentUser.OpenSubKey(path[..^".Current".Length] + ".Default");
                events[path] = RegValue.Read(def, "");
            }
            return JsonSerializer.Serialize(new State(new RegValue(nameof(RegistryValueKind.String), ".Default"), events));
        }
    }

    public string Describe(string value)
    {
        var s = JsonSerializer.Deserialize<State>(value)!;
        var withSound = s.Events.Values.Count(v => v.Exists && !string.IsNullOrEmpty(v.Data));
        return $"scheme {s.Scheme.Data ?? "(none)"}, {withSound} of {s.Events.Count} events have a sound";
    }

    /// <summary>
    /// Every key named ".Current" anywhere under Apps, as a path relative to HKCU. Matched without
    /// regard to case, like the probe: v0.1.0 matched case-sensitively and found 63 where the probe
    /// found 72, so events whose key is spelled ".current" kept their sound.
    /// </summary>
    private static List<string> CurrentKeys()
    {
        var result = new List<string>();
        void Walk(RegistryKey key, string path)
        {
            foreach (var name in key.GetSubKeyNames())
            {
                var child = $@"{path}\{name}";
                if (name.Equals(".Current", StringComparison.OrdinalIgnoreCase)) { result.Add(child); continue; }
                using var sub = key.OpenSubKey(name);
                if (sub is not null) Walk(sub, child);
            }
        }
        using var apps = Registry.CurrentUser.OpenSubKey(AppsPath);
        if (apps is not null) Walk(apps, AppsPath);
        return result;
    }
}

/// <summary>
/// #15 Notification banners off, so nothing pops up over QLC+ or on a projected screen.
/// The probe found the value absent (which means "on"), so restore deletes it again.
/// </summary>
public sealed class ToastSetting(ILog log) : ISetting
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";

    public string Id => "notifications.toasts";
    public string DisplayName => "Notification banners";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "Off";

    public string Read()
    {
        using var k = Registry.CurrentUser.OpenSubKey(KeyPath);
        return JsonSerializer.Serialize(RegValue.Read(k, "ToastEnabled"));
    }

    public void Apply() => Write(new RegValue(nameof(RegistryValueKind.DWord), "0"));
    public bool IsShowState(string current) => JsonSerializer.Deserialize<RegValue>(current)!.Data == "0";
    public void Restore(string saved) => Write(JsonSerializer.Deserialize<RegValue>(saved)!);
    public string? WindowsDefault => JsonSerializer.Serialize(RegValue.Missing);

    public string Describe(string value)
    {
        var v = JsonSerializer.Deserialize<RegValue>(value)!;
        return !v.Exists ? "On (Windows default)" : v.Data == "0" ? "Off" : "On";
    }

    public string? Note => "Windows may only stop banners after Explorer restarts or you sign out and back in. Show Mode won't restart Explorer for you. Turning on Do Not Disturb (checklist below) covers it either way.";

    private void Write(RegValue value)
    {
        log.Info($"> registry HKCU\\{KeyPath} ToastEnabled = {value}");
        using var k = Registry.CurrentUser.CreateSubKey(KeyPath);
        value.WriteTo(k, "ToastEnabled");
    }
}

/// <summary>
/// #16 Pause Windows Update for 7 days, the same registry values the Settings "Pause" button
/// writes, so an update can't start downloading or nag for a restart during the show.
/// Best effort: Windows decides what it honours. The values were absent on the laptop, so
/// restore deletes them again.
/// </summary>
public sealed class WindowsUpdatePauseSetting(ILog log, Func<DateTimeOffset>? clock = null) : ISetting
{
    private const string KeyPath = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private static readonly string[] Names =
    [
        "PauseUpdatesStartTime", "PauseUpdatesExpiryTime",
        "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime",
        "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime",
    ];

    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);

    public string Id => "updates.pause";
    public string DisplayName => "Windows Update paused (best effort)";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "Paused for 7 days";

    public string Read()
    {
        using var k = Registry.LocalMachine.OpenSubKey(KeyPath);
        return JsonSerializer.Serialize(new SortedDictionary<string, RegValue>(Names.ToDictionary(n => n, n => RegValue.Read(k, n)), StringComparer.Ordinal));
    }

    public void Apply()
    {
        var now = _clock().UtcDateTime;
        string Iso(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var start = Iso(now);
        var end = Iso(now.AddDays(7));
        log.Info($"> registry HKLM\\{KeyPath}: pause from {start} until {end}");
        using var k = Registry.LocalMachine.CreateSubKey(KeyPath);
        foreach (var n in Names)
            k.SetValue(n, n.Contains("Start") ? start : end, RegistryValueKind.String);
    }

    /// <summary>Show state = all three pauses still run for at least another hour.</summary>
    public bool IsShowState(string current)
    {
        var v = Parse(current);
        var soon = _clock().UtcDateTime.AddHours(1);
        return new[] { "PauseUpdatesExpiryTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesEndTime" }
            .All(n => DateTime.TryParse(v[n].Data, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) && t > soon);
    }

    public void Restore(string saved)
    {
        var v = Parse(saved);
        log.Info($"> registry HKLM\\{KeyPath}: restore pause values ({string.Join(", ", v.Select(kv => $"{kv.Key}={kv.Value}"))})");
        using var k = Registry.LocalMachine.CreateSubKey(KeyPath);
        foreach (var (name, value) in v) value.WriteTo(k, name);
    }

    public string? WindowsDefault => JsonSerializer.Serialize(Names.ToDictionary(n => n, _ => RegValue.Missing));

    public string Describe(string value)
    {
        var v = Parse(value);
        return v["PauseUpdatesExpiryTime"].Exists ? $"paused until {v["PauseUpdatesExpiryTime"].Data}" : "not paused";
    }

    public string? Note => "Best effort: Windows may still install urgent security fixes, but it shouldn't start updates or restarts during the show.";

    private static Dictionary<string, RegValue> Parse(string json) => JsonSerializer.Deserialize<Dictionary<string, RegValue>>(json)!;
}
