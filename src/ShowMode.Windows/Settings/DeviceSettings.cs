using System.Management;
using System.Text.Json;
using ShowMode.Core;

namespace ShowMode.Windows.Settings;

/// <summary>
/// #13 Untick "Allow the computer to turn off this device to save power" on the USB
/// controllers and hubs, so Windows can't power down the port the DMX interface hangs off.
/// The probe showed the controllers' IDs start with PCI\ (so matching "USB" in the name
/// missed them) and that the FTDI device has no such switch of its own. Matching is therefore
/// by device class: USB controllers and hubs, USB4 entries, and anything FTDI (VID_0403).
/// </summary>
public sealed class DevicePowerSetting(ILog log) : ISetting
{
    public string Id => "devices.allow-turn-off";
    public string DisplayName => "USB ports: allow Windows to turn off";
    public SettingKind Kind => SettingKind.Automated;
    public string ShowValueText => "Not allowed";

    public string Read() => JsonSerializer.Serialize(new SortedDictionary<string, bool>(
        Matching().ToDictionary(m => m.Instance, m => (bool)m.Obj["Enable"])));

    public void Apply()
    {
        foreach (var (instance, obj) in Matching()) Set(instance, obj, false);
    }

    public bool IsShowState(string current)
    {
        var states = Parse(current);
        return states.Count > 0 && states.Values.All(enabled => !enabled);
    }

    /// <summary>Devices that have since been unplugged are skipped; they get Windows' default when next connected.</summary>
    public void Restore(string saved)
    {
        var want = Parse(saved);
        foreach (var (instance, obj) in Matching())
            if (want.TryGetValue(instance, out var enable)) Set(instance, obj, enable);
    }

    public bool IsRestored(string saved, string current)
    {
        var want = Parse(saved);
        return Parse(current).All(kv => !want.TryGetValue(kv.Key, out var w) || w == kv.Value);
    }

    public string? WindowsDefault => JsonSerializer.Serialize(Matching().ToDictionary(m => m.Instance, _ => true));

    public string Describe(string value)
    {
        var states = Parse(value);
        var off = states.Count(kv => !kv.Value);
        return $"{states.Count - off} of {states.Count} allowed to turn off";
    }

    private void Set(string instance, ManagementObject obj, bool enable)
    {
        log.Info($"> WMI root\\wmi MSPower_DeviceEnable[{instance}].Enable = {enable}");
        obj["Enable"] = enable;
        obj.Put();
    }

    private static Dictionary<string, bool> Parse(string json) => JsonSerializer.Deserialize<Dictionary<string, bool>>(json) ?? [];

    private static List<(string Instance, ManagementObject Obj)> Matching()
    {
        var usbDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var pnp = new ManagementObjectSearcher(@"root\cimv2", "SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass = 'USB'"))
            foreach (ManagementObject o in pnp.Get())
                if (o["PNPDeviceID"] is string id) usbDevices.Add(id);

        var result = new List<(string, ManagementObject)>();
        using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM MSPower_DeviceEnable");
        foreach (ManagementObject o in searcher.Get())
        {
            var instance = (string)o["InstanceName"];
            var device = System.Text.RegularExpressions.Regex.Replace(instance, @"_\d+$", "");
            if (usbDevices.Contains(device)
                || instance.StartsWith(@"USB4\", StringComparison.OrdinalIgnoreCase)
                || instance.Contains("VID_0403", StringComparison.OrdinalIgnoreCase))
                result.Add((instance, o));
        }
        return result;
    }
}

/// <summary>
/// Optional: Wi-Fi off (the adapter is disabled, not Airplane mode, so Bluetooth is unaffected).
/// Stops background downloads, sync and update traffic, and notifications that arrive over the network.
/// The probe found two "ghost" copies of the Wi-Fi adapter, so only adapters that are present count.
/// </summary>
public sealed class WifiSetting(ILog log) : ISetting
{
    public string Id => "network.wifi";
    public string DisplayName => "Wi-Fi";
    public SettingKind Kind => SettingKind.Optional;
    public string ShowValueText => "Off";

    public string Read() => JsonSerializer.Serialize(new SortedDictionary<string, bool>(
        Adapters().ToDictionary(a => (string)a["InterfaceGuid"], a => Convert.ToUInt32(a["InterfaceAdminStatus"]) == 1)));

    public void Apply()
    {
        foreach (var a in Adapters()) Invoke(a, "Disable");
    }

    public bool IsShowState(string current) => Parse(current).Values.All(up => !up);

    public void Restore(string saved)
    {
        var want = Parse(saved);
        foreach (var a in Adapters())
            if (want.TryGetValue((string)a["InterfaceGuid"], out var up)) Invoke(a, up ? "Enable" : "Disable");
    }

    public bool IsRestored(string saved, string current)
    {
        var want = Parse(saved);
        return Parse(current).All(kv => !want.TryGetValue(kv.Key, out var w) || w == kv.Value);
    }

    public string? WindowsDefault => JsonSerializer.Serialize(Adapters().ToDictionary(a => (string)a["InterfaceGuid"], _ => true));

    public string Describe(string value)
    {
        var states = Parse(value);
        return states.Count == 0 ? "no Wi-Fi adapter found" : states.Values.All(v => v) ? "On" : states.Values.All(v => !v) ? "Off" : "mixed";
    }

    private void Invoke(ManagementObject adapter, string method)
    {
        var name = adapter["Name"];
        log.Info($"> WMI root\\StandardCimv2 MSFT_NetAdapter[{name}].{method}()");
        // The (name, object[]) overload throws NullReferenceException inside System.Management after the
        // method has already run (seen in the v0.1.0 self-test), so use the in/out-parameters overload.
        var outParams = adapter.InvokeMethod(method, null, null);
        var rc = outParams?.Properties.Cast<PropertyData>().Any(p => p.Name == "ReturnValue") == true
            ? Convert.ToUInt32(outParams["ReturnValue"])
            : 0u;
        log.Info($"  result {rc}");
        if (rc != 0) throw new InvalidOperationException($"{method} on adapter '{name}' returned {rc}.");
    }

    private static Dictionary<string, bool> Parse(string json) => JsonSerializer.Deserialize<Dictionary<string, bool>>(json) ?? [];

    // NdisPhysicalMedium 9 = native 802.11. InterfaceOperationalStatus 6 = "not present" (a ghost adapter).
    private static List<ManagementObject> Adapters()
    {
        using var s = new ManagementObjectSearcher(@"root\StandardCimv2",
            "SELECT * FROM MSFT_NetAdapter WHERE NdisPhysicalMedium = 9 AND InterfaceOperationalStatus <> 6");
        return s.Get().Cast<ManagementObject>().ToList();
    }
}
