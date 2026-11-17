using System.Diagnostics;
using System.Text;

namespace ShowMode.Core;

public sealed record CommandResult(string CommandLine, int ExitCode, string StdOut, string StdErr)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>Throws with the full command output if the command failed.</summary>
    public CommandResult EnsureSuccess()
    {
        if (!Succeeded)
            throw new InvalidOperationException(
                $"Command failed (exit code {ExitCode}): {CommandLine}\n{StdErr.Trim()}\n{StdOut.Trim()}".Trim());
        return this;
    }
}

public interface ICommandRunner
{
    CommandResult Run(string fileName, params string[] args);
}

/// <summary>
/// Runs an external program (powercfg, netsh...) and logs exactly what was run,
/// the exit code, and everything it printed.
/// </summary>
public sealed class ProcessCommandRunner(ILog log, TimeSpan? timeout = null) : ICommandRunner
{
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(60);

    public CommandResult Run(string fileName, params string[] args)
    {
        var commandLine = FormatCommandLine(fileName, args);
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        log.Info($"> {commandLine}");
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {fileName}");
        // Read both streams concurrently so a full stderr pipe can't deadlock the child.
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(_timeout))
        {
            try { p.Kill(entireProcessTree: true); } catch { /* already gone */ }
            log.Error($"  timed out after {_timeout.TotalSeconds:0}s: {commandLine}");
            throw new TimeoutException($"{commandLine} did not finish within {_timeout.TotalSeconds:0} seconds.");
        }
        p.WaitForExit();

        var result = new CommandResult(commandLine, p.ExitCode, stdout.Result, stderr.Result);
        var sb = new StringBuilder($"  exit code {result.ExitCode}");
        if (result.StdOut.Trim().Length > 0) sb.Append("\n  stdout: ").Append(result.StdOut.Trim());
        if (result.StdErr.Trim().Length > 0) sb.Append("\n  stderr: ").Append(result.StdErr.Trim());
        log.Write(result.Succeeded ? LogLevel.Info : LogLevel.Warn, sb.ToString());
        return result;
    }

    public static string FormatCommandLine(string fileName, IEnumerable<string> args) =>
        string.Join(' ', new[] { fileName }.Concat(args).Select(a => a.Length == 0 || a.Contains(' ') ? $"\"{a}\"" : a));
}
