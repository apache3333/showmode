using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ShowMode.Windows;

public enum CheckState { Good, Warning, Bad, Info }

public sealed record CheckResult(string Name, CheckState State, string Text);

/// <summary>Read-only pre-show checks, refreshed every few seconds.</summary>
public static class Checks
{
    public static IReadOnlyList<CheckResult> RunAll() =>
    [
        Safe("Power", Power),
        Safe("DMX interface", Dmx),
        Safe("QLC+", () => Process("QLC+", "qlcplus")),
        Safe("Multiplay", () => Process("Multiplay", "MultiPlay")),
        Safe("Windows restart", PendingReboot),
    ];

    private static CheckResult Safe(string name, Func<CheckResult> check)
    {
        try { return check(); }
        catch (Exception ex) { return new CheckResult(name, CheckState.Warning, $"Couldn't check: {ex.Message}"); }
    }

    public static (bool OnAc, int? BatteryPercent) PowerStatus()
    {
        if (!Native.GetSystemPowerStatus(out var s)) throw new System.ComponentModel.Win32Exception();
        return (s.ACLineStatus == 1, s.BatteryLifePercent == 255 ? null : s.BatteryLifePercent);
    }

    private static CheckResult Power()
    {
        var (ac, pct) = PowerStatus();
        var battery = pct is null ? "battery unknown" : $"battery {pct}%";
        return ac
            ? new("Power", CheckState.Good, $"Plugged in ({battery})")
            : new("Power", pct is < 50 ? CheckState.Bad : CheckState.Warning, $"ON BATTERY ({battery}). Plug in the charger.");
    }

    /// <summary>
    /// FTDI VID 0403 / PID 6001 is a generic chip, so this shows the serial number rather than
    /// claiming it is definitely the ENTTEC. The COM port comes from the device name, because
    /// Win32_SerialPort doesn't list FTDI ports (probe finding).
    /// </summary>
    public static CheckResult Dmx()
    {
        var usb = new List<string>();
        var ports = new List<string>();
        using var s = new ManagementObjectSearcher(@"root\cimv2",
            "SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%VID_0403%PID_6001%'");
        foreach (ManagementObject o in s.Get())
        {
            var id = (string)o["PNPDeviceID"];
            var name = o["Name"] as string ?? "";
            if (id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)) usb.Add(id.Split('\\').Last());
            var com = Regex.Match(name, @"\((COM\d+)\)");
            if (com.Success) ports.Add(com.Groups[1].Value);
        }
        if (usb.Count == 0)
            return new("DMX interface", CheckState.Bad, "NOT DETECTED: no FTDI device (VID_0403 PID_6001) is plugged in.");
        var port = ports.Count > 0 ? $" on {string.Join(", ", ports)}" : " (no COM port)";
        return new("DMX interface", CheckState.Good, $"FTDI device, serial {string.Join(", ", usb)}{port}");
    }

    private static CheckResult Process(string name, string processName)
    {
        var n = System.Diagnostics.Process.GetProcessesByName(processName).Length;
        return n switch
        {
            0 => new(name, CheckState.Warning, "Not running"),
            1 => new(name, CheckState.Good, "Running"),
            _ => new(name, CheckState.Info, $"Running ({n} processes)"),
        };
    }

    public static bool RebootPending()
    {
        using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
        return wu is not null || cbs is not null;
    }

    private static CheckResult PendingReboot() => RebootPending()
        ? new("Windows restart", CheckState.Bad, "Windows is waiting to restart. Reboot BEFORE the show, not during it.")
        : new("Windows restart", CheckState.Good, "No restart pending");
}
