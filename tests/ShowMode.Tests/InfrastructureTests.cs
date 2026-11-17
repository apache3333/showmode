using ShowMode.Core;

namespace ShowMode.Tests;

public sealed class InfrastructureTests : IDisposable
{
    private readonly TempDir _dir = new();
    public void Dispose() => _dir.Dispose();

    [Fact]
    public void AtomicFile_ReplacesContent_AndLeavesNoTempFile()
    {
        var path = Path.Combine(_dir.Path, "a.json");
        AtomicFile.WriteAllText(path, "one");
        AtomicFile.WriteAllText(path, "two");
        Assert.Equal("two", File.ReadAllText(path));
        Assert.Equal(["a.json"], Directory.GetFiles(_dir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void Snapshot_RoundTripsThroughJson()
    {
        var store = new SnapshotStore(_dir.Path);
        var snap = new Snapshot { CreatedAt = DateTimeOffset.Now, AppVersion = "0.1.0" };
        snap.Items.Add(new SnapshotItem { Id = "x", Name = "X", Value = "{\"ac\":1}", SavedAt = DateTimeOffset.Now });
        store.Save(snap);
        var loaded = store.Load()!;
        Assert.Equal("{\"ac\":1}", loaded.Find("x")!.Value);
        Assert.Equal("0.1.0", loaded.AppVersion);
    }

    [Fact]
    public void Snapshot_ArchiveNeverOverwritesAnEarlierArchive()
    {
        var store = new SnapshotStore(_dir.Path);
        var now = DateTimeOffset.Now;
        for (var i = 0; i < 2; i++)
        {
            store.Save(new Snapshot { CreatedAt = now });
            store.Archive(now);
        }
        Assert.Equal(2, Directory.GetFiles(store.ArchiveDir).Length);
    }

    [Fact]
    public void FileLog_AppendsToADailyFile_AndIndentsMultilineMessages()
    {
        var time = new DateTimeOffset(2026, 11, 17, 19, 0, 0, TimeSpan.FromHours(8));
        var log = new FileLog(_dir.Path, () => time);
        LogEntry? seen = null;
        log.Written += e => seen = e;

        log.Info("first");
        log.Error("boom", new InvalidOperationException("inner detail"));

        var text = File.ReadAllText(Path.Combine(_dir.Path, "showmode-2026-11-17.log"));
        Assert.Contains("2026-11-17 19:00:00.000 +08:00 [INFO ] first", text);
        Assert.Contains("[ERROR] boom", text);
        Assert.Contains("inner detail", text);
        Assert.All(text.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            line => Assert.True(line.StartsWith("2026-") || line.StartsWith(' ')));
        Assert.Equal(LogLevel.Error, seen!.Level);
        Assert.Equal(2, log.Recent.Count);
    }

    [Fact]
    public void AppSettings_MissingOrDamagedFileGivesDefaults()
    {
        var log = new ListLog();
        var store = new AppSettingsStore(_dir.Path, log);
        Assert.False(store.Load().TurnOffWifi);

        store.Save(new AppSettings { TurnOffWifi = true, QlcPath = "qlcplus.exe" });
        Assert.True(store.Load().TurnOffWifi);

        File.WriteAllText(store.SettingsPath, "garbage");
        Assert.False(store.Load().TurnOffWifi);
        Assert.Contains(Directory.GetFiles(_dir.Path), f => f.Contains(".damaged-"));
    }

    [Fact]
    public void StateDiff_ReportsChangedAddedAndRemoved()
    {
        var a = new Dictionary<string, string> { ["same"] = "1", ["changed"] = "1", ["gone"] = "1" };
        var b = new Dictionary<string, string> { ["same"] = "1", ["changed"] = "2", ["new"] = "1" };
        var diff = StateDiff.Compare(a, b);
        Assert.Equal(["changed", "gone", "new"], diff.Select(d => d.Id));
    }

    [Fact]
    public void CommandRunner_LogsCommandExitCodeAndOutput()
    {
        if (OperatingSystem.IsWindows()) return; // uses /bin/sh; the Windows commands are proven on the laptop
        var log = new ListLog();
        var r = new ProcessCommandRunner(log).Run("/bin/sh", "-c", "echo out; echo err >&2; exit 3");
        Assert.Equal(3, r.ExitCode);
        Assert.Equal("out", r.StdOut.Trim());
        Assert.Equal("err", r.StdErr.Trim());
        Assert.Contains("> /bin/sh -c \"echo out; echo err >&2; exit 3\"", log.All);
        Assert.Contains("exit code 3", log.All);
        Assert.Throws<InvalidOperationException>(() => r.EnsureSuccess());
    }
}
