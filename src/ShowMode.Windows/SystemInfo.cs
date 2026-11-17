using System.IO.Compression;
using System.Management;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using ShowMode.Core;

namespace ShowMode.Windows;

/// <summary>Session header for the log, and the Export diagnostics zip.</summary>
public static class SystemInfo
{
    public static bool IsElevated()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static string SessionHeader(string version, bool dryRun, string[] args)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== SESSION START: Show Mode {version} ===");
        sb.AppendLine($"Started     : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Arguments   : {(args.Length == 0 ? "(none)" : string.Join(' ', args))}{(dryRun ? "  [DRY RUN]" : "")}");
        sb.AppendLine($"Machine     : {Try(() => Wmi("Win32_ComputerSystem", "Manufacturer", "Model", "SystemFamily"))}");
        sb.AppendLine($"BIOS        : {Try(() => Wmi("Win32_BIOS", "SMBIOSBIOSVersion"))}");
        sb.AppendLine($"Windows     : {Try(WindowsBuild)}");
        sb.AppendLine($"Elevated    : {Try(() => IsElevated().ToString())}");
        sb.AppendLine($"Power       : {Try(() => { var (ac, pct) = Checks.PowerStatus(); return $"{(ac ? "AC" : "battery")}, battery {pct}%"; })}");
        sb.Append($"Power plan  : {Try(() => { var p = new PowerApi(new NullRunner()); var g = p.GetActiveScheme(); return $"{p.FriendlyName(g)} ({g})"; })}");
        return sb.ToString();
    }

    public static string WindowsBuild()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return $"{k?.GetValue("EditionID")} {k?.GetValue("DisplayVersion")} build {k?.GetValue("CurrentBuild")}.{k?.GetValue("UBR")}";
    }

    private static string Wmi(string cls, params string[] props)
    {
        using var s = new ManagementObjectSearcher(@"root\cimv2", $"SELECT {string.Join(",", props)} FROM {cls}");
        var o = s.Get().Cast<ManagementObject>().First();
        return string.Join(" ", props.Select(p => o[p]?.ToString()));
    }

    private static string Try(Func<string> f)
    {
        try { return f(); } catch (Exception ex) { return $"(unavailable: {ex.Message})"; }
    }

    private sealed class NullRunner : ICommandRunner
    {
        public CommandResult Run(string fileName, params string[] args) => throw new NotSupportedException();
    }

    /// <summary>
    /// Writes showmode-diagnostics-&lt;time&gt;.zip to the Desktop: logs, snapshot, settings,
    /// archived snapshots, powercfg output and device power states.
    /// </summary>
    public static string ExportDiagnostics(string dataDir, ShowEngine engine, ICommandRunner commands, ILog log)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var zipPath = Path.Combine(desktop, $"showmode-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        log.Info($"Exporting diagnostics to {zipPath}");
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

        void AddText(string name, string text)
        {
            var e = zip.CreateEntry(name);
            using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
            w.Write(text);
        }

        void AddFile(string path, string name)
        {
            // FileShare.ReadWrite: today's log is still open for appending.
            using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var dst = zip.CreateEntry(name).Open();
            src.CopyTo(dst);
        }

        foreach (var f in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
        {
            try { AddFile(f, Path.GetRelativePath(dataDir, f).Replace('\\', '/')); }
            catch (Exception ex) { AddText(Path.GetFileName(f) + ".error.txt", ex.ToString()); }
        }

        foreach (var (name, args) in new (string, string[])[]
                 {
                     ("powercfg-q.txt", ["/q"]),
                     ("powercfg-qh.txt", ["/qh"]),
                     ("powercfg-getactivescheme.txt", ["/getactivescheme"]),
                     ("powercfg-list.txt", ["/list"]),
                     ("powercfg-requests.txt", ["/requests"]),
                     ("powercfg-a.txt", ["/a"]),
                 })
        {
            try
            {
                var r = commands.Run("powercfg.exe", args);
                AddText(name, $"> {r.CommandLine}\nexit code {r.ExitCode}\n\n{r.StdOut}\n{r.StdErr}");
            }
            catch (Exception ex) { AddText(name, ex.ToString()); }
        }

        AddText("device-power.txt", Try(DevicePowerDump));
        AddText("settings-now.txt", string.Join("\n\n", engine.Capture().Select(kv => $"[{kv.Key}]\n{kv.Value}")));
        AddText("pre-show-checks.txt", string.Join("\n", Checks.RunAll().Select(c => $"{c.State,-8} {c.Name}: {c.Text}")));
        log.Ok($"Diagnostics written to {zipPath}");
        return zipPath;
    }

    private static string DevicePowerDump()
    {
        var sb = new StringBuilder();
        using var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM MSPower_DeviceEnable");
        foreach (ManagementObject o in s.Get())
            sb.AppendLine($"Enable={o["Enable"],-5} Active={o["Active"],-5} {o["InstanceName"]}");
        return sb.ToString();
    }
}
