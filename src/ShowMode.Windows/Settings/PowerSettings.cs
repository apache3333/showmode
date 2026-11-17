using Microsoft.Win32;
using ShowMode.Core;

namespace ShowMode.Windows.Settings;

/// <summary>
/// #1 Power plan. Show Mode switches to its own "Show Mode" plan, copied from whatever plan
/// was active, so your own plan is never edited and going back is just switching plans.
/// The power values below are then written into that copy.
/// If the copy can't be made, this item fails but the values still go into your current plan
/// (each one was snapshotted), so Back to Normal still restores them.
/// </summary>
public sealed class PowerPlanSetting(PowerApi power) : ISetting
{
    public string Id => "power.plan";
    public string DisplayName => "Power plan";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "Show Mode plan";

    public string Read() => power.GetActiveScheme().ToString();

    public void Apply()
    {
        var active = power.GetActiveScheme();
        if (active == PowerApi.ShowPlan) return;
        // A Show plan that exists but isn't active is left over from an interrupted run. Rebuild it from the current plan.
        if (power.SchemeExists(PowerApi.ShowPlan)) power.Run("/delete", PowerApi.ShowPlan.ToString());
        power.Run("/duplicatescheme", active.ToString(), PowerApi.ShowPlan.ToString());
        power.Run("/changename", PowerApi.ShowPlan.ToString(), "Show Mode", "Made by the Show Mode app. Back to Normal deletes it.");
        power.Run("/setactive", PowerApi.ShowPlan.ToString());
    }

    public bool IsShowState(string current) => Guid.Parse(current) == PowerApi.ShowPlan;

    public void Restore(string saved)
    {
        var target = Target(saved);
        power.Run("/setactive", target.ToString());
        if (power.SchemeExists(PowerApi.ShowPlan)) power.Run("/delete", PowerApi.ShowPlan.ToString());
    }

    public bool IsRestored(string saved, string current) =>
        Guid.Parse(current) == Target(saved) && !power.SchemeExists(PowerApi.ShowPlan);

    // If the "original" was somehow the Show plan itself, Balanced is the only safe place to go back to.
    private static Guid Target(string saved) => Guid.Parse(saved) is var g && g == PowerApi.ShowPlan ? PowerApi.Balanced : g;

    public string? WindowsDefault => PowerApi.Balanced.ToString();

    public string Describe(string value) => Guid.TryParse(value, out var g) ? $"{power.FriendlyName(g)} ({g})" : value;
}

/// <summary>
/// #2–#11 One power value (sleep timer, lid action, USB power saving...), set the same on
/// mains and battery, so a kicked-out charger can't change the laptop's behaviour mid-show.
/// Reads and writes always use the currently active plan.
/// </summary>
public sealed class PowerValueSetting(
    PowerApi power,
    string id,
    string displayName,
    Guid subgroup,
    Guid setting,
    uint showValue,
    Func<uint, string> describe) : ISetting
{
    public string Id => id;
    public string DisplayName => displayName;
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => describe(showValue);

    public string Read()
    {
        var (ac, dc) = power.ReadValue(power.GetActiveScheme(), subgroup, setting);
        return Format(ac, dc);
    }

    public void Apply() => power.WriteActive(subgroup, setting, showValue, showValue);

    public bool IsShowState(string current) => current == Format(showValue, showValue);

    public void Restore(string saved)
    {
        var (ac, dc) = Parse(saved);
        power.WriteActive(subgroup, setting, ac, dc);
    }

    public string NoDefaultReason =>
        "Lived in the Show Mode plan, which is removed. If the Show Mode plan couldn't be made, check Settings > System > Power.";

    public string Describe(string value)
    {
        var (ac, dc) = Parse(value);
        return ac == dc ? $"{describe(ac)} (plugged in and on battery)" : $"plugged in: {describe(ac)}, on battery: {describe(dc)}";
    }

    private static string Format(uint ac, uint dc) => $"ac={ac};dc={dc}";

    private static (uint Ac, uint Dc) Parse(string value)
    {
        var parts = value.Split(';').Select(p => p.Split('=')).ToDictionary(p => p[0], p => uint.Parse(p[1]));
        return (parts["ac"], parts["dc"]);
    }

    // ---- value describers

    public static string Seconds(uint s) => s switch
    {
        0 => "Never",
        0xFFFFFFFF or 0x7FFFFFFF => $"Never ({s:x})",
        < 60 => $"{s} s",
        _ when s % 3600 == 0 => $"{s / 3600} h",
        _ when s % 60 == 0 => $"{s / 60} min",
        _ => $"{s / 60} min {s % 60} s",
    };

    public static Func<uint, string> Choices(params string[] names) =>
        v => v < names.Length ? names[v] : $"value {v}";
}

/// <summary>
/// #4 Hibernation off. On a Modern Standby laptop, standby can quietly turn into hibernation
/// after a while. With hibernation off that can't happen at all.
/// </summary>
public sealed class HibernationSetting(PowerApi power) : ISetting
{
    public string Id => "power.hibernation";
    public string DisplayName => "Hibernation";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "Off";

    // HibernateEnabled is only written once someone runs powercfg /hibernate; until then the default applies.
    public string Read()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
        var v = key?.GetValue("HibernateEnabled") ?? key?.GetValue("HibernateEnabledDefault") ?? 1;
        return Convert.ToInt32(v) != 0 ? "on" : "off";
    }

    public void Apply() => power.Run("/hibernate", "off");
    public bool IsShowState(string current) => current == "off";
    public void Restore(string saved) => power.Run("/hibernate", saved == "on" ? "on" : "off");
    public string? WindowsDefault => "on";
    public string Describe(string value) => value == "on" ? "On" : "Off";
}

/// <summary>
/// #12 Power mode = Best performance (the slider in Settings > Power). Stops the CPU and GPU
/// being throttled to save battery during the show. This build has no powercfg command for it,
/// so it uses the same powrprof.dll calls as the Settings app.
/// </summary>
public sealed class PowerModeSetting(ILog log) : ISetting
{
    public static readonly Guid BestPerformance = new("ded574b5-45a0-4f42-8737-46345c09c238");

    private static readonly Dictionary<Guid, string> Names = new()
    {
        [new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a")] = "Best power efficiency",
        [Guid.Empty] = "Balanced",
        [new Guid("3af9b8d9-7c97-431d-ad78-34a8bfea439f")] = "Better performance",
        [BestPerformance] = "Best performance",
    };

    public string Id => "power.mode";
    public string DisplayName => "Power mode";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "Best performance";

    public string Read()
    {
        Native.Check(Native.PowerGetActualOverlayScheme(out var actual), "PowerGetActualOverlayScheme");
        return actual.ToString();
    }

    public void Apply() => Set(BestPerformance);
    public bool IsShowState(string current) => Guid.Parse(current) == BestPerformance;
    public void Restore(string saved) => Set(Guid.Parse(saved));
    public string? WindowsDefault => Guid.Empty.ToString();

    // Describes the stored value only. (v0.1.0 also printed the live "in effect" mode here, which
    // made historical "before" values look wrong.) The effective mode is logged after each change.
    public string Describe(string value) => Name(Guid.Parse(value));

    private void Set(Guid overlay)
    {
        log.Info($"> powrprof!PowerSetActiveOverlayScheme({overlay}) [{Name(overlay)}]");
        var rc = Native.PowerSetActiveOverlayScheme(overlay);
        log.Info($"  result {rc}");
        Native.Check(rc, "PowerSetActiveOverlayScheme");
        if (Native.PowerGetEffectiveOverlayScheme(out var effective) == 0)
            log.Info($"  power mode in effect now: {Name(effective)} (on {(Checks.PowerStatus().OnAc ? "mains" : "battery")})");
    }

    private static string Name(Guid g) => Names.TryGetValue(g, out var n) ? n : g.ToString();
}
