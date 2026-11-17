using System.Diagnostics;
using ShowMode.Core;

namespace ShowMode.Windows;

/// <summary>Finds and starts QLC+ and Multiplay.</summary>
public static class Launcher
{
    public static string? FindQlc()
    {
        var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System)) ?? "";
        return FirstExisting(
            Path.Combine(root, "QLC+", "qlcplus.exe"), // where the QLC+ installer puts it by default (confirmed on the laptop)
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "QLC+", "qlcplus.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "QLC+", "qlcplus.exe"));
    }

    /// <summary>Multiplay is often a portable copy (the laptop's is on the Desktop), so the Desktop is searched too.</summary>
    public static string? FindMultiplay()
    {
        var installed = FirstExisting(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MultiPlay", "MultiPlay.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MultiPlay", "MultiPlay.exe"));
        if (installed is not null) return installed;
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            return Directory.EnumerateFiles(desktop, "MultiPlay.exe", options)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static string? FirstExisting(params string[] paths) => paths.FirstOrDefault(File.Exists);

    /// <summary>
    /// QLC+ documents "-o / --open &lt;file&gt;" (open a workspace) and "-p / --operate" (start in
    /// Operate mode): https://docs.qlcplus.org/v4/advanced/command-line-parameters
    /// </summary>
    public static void StartQlc(string exe, string? workspace, bool operate, ILog log)
    {
        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(workspace)) { args.Add("--open"); args.Add(workspace); }
        if (operate) args.Add("--operate");
        Start(exe, args, log);
    }

    /// <summary>
    /// The MultiPlay manual documents no command-line options; it has "Reload Last Cue List On
    /// Startup" instead. The show file is passed as the only argument, which is how Windows
    /// opens a file with a program, but whether Multiplay honours it is unconfirmed.
    /// </summary>
    public static void StartMultiplay(string exe, string? showFile, ILog log) =>
        Start(exe, string.IsNullOrWhiteSpace(showFile) ? [] : [showFile], log);

    private static void Start(string exe, IReadOnlyList<string> args, ILog log)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        log.Info($"> start {ProcessCommandRunner.FormatCommandLine(exe, args)}");
        using var p = Process.Start(psi);
        log.Info($"  started, process id {p?.Id}");
    }

    /// <summary>Lenovo Vantage is a Store app; this is its launch target if installed (it wasn't at probe time).</summary>
    public static string? FindLenovoVantage()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
        var installed = k?.GetSubKeyNames().Any(n => n.StartsWith("E046963F.LenovoCompanion_", StringComparison.OrdinalIgnoreCase)) == true;
        return installed ? @"shell:AppsFolder\E046963F.LenovoCompanion_k1h2ywk1493x8!App" : null;
    }

    /// <summary>Intel Graphics Software is a desktop app on Lunar Lake; looked for under Program Files\Intel.</summary>
    public static string? FindIntelGraphics()
    {
        try
        {
            var intel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Intel");
            if (!Directory.Exists(intel)) return null;
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            return Directory.EnumerateFiles(intel, "IntelGraphicsSoftware.exe", options).FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Opens a Settings page (ms-settings:...) or a program.</summary>
    public static void Open(string target, ILog log)
    {
        log.Info($"> open {target}");
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }
}
