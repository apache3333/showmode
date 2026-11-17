using ShowMode.Core;

namespace ShowMode.Tests;

/// <summary>Stands in for the laptop's real state: setting id → current value.</summary>
public sealed class FakeWorld : Dictionary<string, string>;

/// <summary>A setting backed by <see cref="FakeWorld"/>, with switches to simulate every kind of failure.</summary>
public sealed class FakeSetting(FakeWorld world, string id, string showValue, SettingKind kind = SettingKind.Automated) : ISetting
{
    public string Id => id;
    public string DisplayName => $"Fake {id}";
    public SettingKind Kind => kind;
    public string ShowValueText => showValue;

    public bool FailRead { get; set; }
    public bool FailApply { get; set; }
    public bool ApplyDoesNotStick { get; set; }
    public bool FailRestore { get; set; }
    public string? Default { get; set; }
    public Action? BeforeApply { get; set; }
    public List<string> Calls { get; } = [];

    public string Read()
    {
        if (FailRead) throw new InvalidOperationException($"{id}: read failed");
        return world[id];
    }

    public void Apply()
    {
        Calls.Add("apply");
        BeforeApply?.Invoke();
        if (FailApply) throw new InvalidOperationException($"{id}: access denied");
        if (!ApplyDoesNotStick) world[id] = showValue;
    }

    public bool IsShowState(string current) => current == showValue;

    public void Restore(string saved)
    {
        Calls.Add("restore");
        if (FailRestore) throw new InvalidOperationException($"{id}: restore failed");
        world[id] = saved;
    }

    public string? WindowsDefault => Default;
}

public sealed class ListLog : ILog
{
    public List<LogEntry> Entries { get; } = [];
    public void Write(LogLevel level, string message) => Entries.Add(new LogEntry(DateTimeOffset.Now, level, message));
    public string All => string.Join("\n", Entries.Select(e => e.ToString()));
}

public sealed class Callback(Action<ItemReport> onReport) : IProgress<ItemReport>
{
    public void Report(ItemReport value) => onReport(value);
}

public sealed class SimulatedCrash : Exception;

/// <summary>A temp folder standing in for %ProgramData%\ShowMode, deleted after each test.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "showmode-tests-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public void Dispose() { try { Directory.Delete(Path, recursive: true); } catch { } }
}
