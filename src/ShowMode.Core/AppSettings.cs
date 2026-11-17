using System.Text.Json;

namespace ShowMode.Core;

/// <summary>User choices, saved to %ProgramData%\ShowMode\settings.json.</summary>
public sealed class AppSettings
{
    public string? QlcPath { get; set; }
    public string? QlcWorkspace { get; set; }
    public bool QlcOperateMode { get; set; }
    public string? MultiplayPath { get; set; }
    public string? MultiplayShowFile { get; set; }

    /// <summary>The optional "Turn off Wi-Fi" checkbox. Off by default.</summary>
    public bool TurnOffWifi { get; set; }
}

public sealed class AppSettingsStore(string dataDir, ILog log)
{
    public string SettingsPath => Path.Combine(dataDir, "settings.json");

    /// <summary>Never throws: a missing or damaged file gives defaults (a damaged one is kept aside).</summary>
    public AppSettings Load()
    {
        if (!File.Exists(SettingsPath)) return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), SnapshotStore.Json) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            var aside = SettingsPath + $".damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            log.Error($"settings.json can't be read; using defaults and keeping the damaged file as {aside}.", ex);
            try { File.Move(SettingsPath, aside); } catch { /* keep going with defaults */ }
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        AtomicFile.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, SnapshotStore.Json));
        log.Info($"Settings saved to {SettingsPath}.");
    }
}
