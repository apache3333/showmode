using System.Text;

namespace ShowMode.Core;

public enum LogLevel { Info, Ok, Warn, Error }

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Message)
{
    public override string ToString()
    {
        var tag = Level switch { LogLevel.Ok => "OK   ", LogLevel.Warn => "WARN ", LogLevel.Error => "ERROR", _ => "INFO " };
        // Continuation lines are indented so every line still starts with a timestamp or whitespace.
        var body = Message.ReplaceLineEndings("\n").Replace("\n", "\n                                      ");
        return $"{Time:yyyy-MM-dd HH:mm:ss.fff zzz} [{tag}] {body}";
    }
}

public interface ILog
{
    void Write(LogLevel level, string message);
}

public static class LogExtensions
{
    public static void Info(this ILog log, string message) => log.Write(LogLevel.Info, message);
    public static void Ok(this ILog log, string message) => log.Write(LogLevel.Ok, message);
    public static void Warn(this ILog log, string message) => log.Write(LogLevel.Warn, message);

    public static void Error(this ILog log, string message, Exception? ex = null) =>
        log.Write(LogLevel.Error, ex is null ? message : $"{message}\n{ex}");
}

/// <summary>
/// Plain-text log, one file per day, append-only, flushed to disk after every line so
/// nothing is lost if the app or the laptop dies. Also keeps recent lines for the UI panel.
/// </summary>
public sealed class FileLog : ILog
{
    private readonly string _dir;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _lock = new();
    private readonly Queue<LogEntry> _recent = new();
    private const int RecentMax = 200;

    public event Action<LogEntry>? Written;

    public FileLog(string dir, Func<DateTimeOffset>? clock = null)
    {
        _dir = dir;
        _clock = clock ?? (() => DateTimeOffset.Now);
        Directory.CreateDirectory(dir);
    }

    public string CurrentFile => Path.Combine(_dir, $"showmode-{_clock():yyyy-MM-dd}.log");

    public IReadOnlyList<LogEntry> Recent
    {
        get { lock (_lock) return _recent.ToArray(); }
    }

    public void Write(LogLevel level, string message)
    {
        var entry = new LogEntry(_clock(), level, message);
        lock (_lock)
        {
            try
            {
                var path = Path.Combine(_dir, $"showmode-{entry.Time:yyyy-MM-dd}.log");
                using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                var bytes = new UTF8Encoding(false).GetBytes(entry + Environment.NewLine);
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            catch
            {
                // Logging must never take the app down. The entry still reaches the UI panel.
            }
            _recent.Enqueue(entry);
            while (_recent.Count > RecentMax) _recent.Dequeue();
        }
        Written?.Invoke(entry);
    }
}
