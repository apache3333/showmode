using ShowMode.Core;

namespace ShowMode.Tests;

public sealed class ShowEngineTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeWorld _world = new() { ["sleep"] = "30 min", ["display"] = "10 min", ["sounds"] = "Windows Default", ["wifi"] = "On" };
    private readonly FakeWorld _original;
    private readonly ListLog _log = new();
    private readonly List<FakeSetting> _settings;
    private static readonly IReadOnlySet<string> NoOptional = new HashSet<string>();

    public ShowEngineTests()
    {
        _original = new FakeWorld();
        foreach (var kv in _world) _original[kv.Key] = kv.Value;
        _settings = NewSettings();
    }

    public void Dispose() => _dir.Dispose();

    private List<FakeSetting> NewSettings() =>
    [
        new(_world, "sleep", "Never"),
        new(_world, "display", "Never"),
        new(_world, "sounds", "None"),
        new(_world, "wifi", "Off", SettingKind.Optional),
    ];

    private SnapshotStore Store => new(_dir.Path);
    private ShowEngine Engine(List<FakeSetting>? settings = null, bool dryRun = false) =>
        new(settings ?? _settings, Store, _log, dryRun);
    private FakeSetting S(string id) => _settings.Single(s => s.Id == id);

    // ------------------------------------------------------------ happy path

    [Fact]
    public void HappyPath_EnterThenBackToNormal_RestoresEveryOriginalAndArchives()
    {
        var engine = Engine();

        var enter = engine.EnterShowMode(NoOptional);
        Assert.True(enter.AllOk);
        Assert.Equal(3, enter.Items.Count(i => i.Result == ItemResult.Ok));
        Assert.Equal("Never", _world["sleep"]);
        Assert.Equal("None", _world["sounds"]);
        Assert.Equal("On", _world["wifi"]); // optional, not ticked
        Assert.True(Store.Exists);
        Assert.Equal(ShowState.Show, engine.GetStatus().State);

        var back = engine.BackToNormal();
        Assert.True(back.AllOk);
        Assert.Equal(_original, _world);
        Assert.False(Store.Exists);
        Assert.Single(Directory.GetFiles(Store.ArchiveDir));
        Assert.Equal(ShowState.Normal, engine.GetStatus().State);
    }

    [Fact]
    public void Enter_SavesTheSnapshotToDiskBeforeChangingAnything()
    {
        S("sleep").BeforeApply = () =>
        {
            var snap = Store.Load();
            Assert.NotNull(snap);
            Assert.Equal("30 min", snap.Find("sleep")!.Value);
            Assert.Equal("10 min", snap.Find("display")!.Value);
            Assert.Equal("30 min", _world["sleep"]); // still untouched
        };
        Assert.True(Engine().EnterShowMode(NoOptional).AllOk);
    }

    [Fact]
    public void Enter_LogsBeforeAppliedReadBackAndResultForEachItem()
    {
        Engine().EnterShowMode(NoOptional);
        Assert.Contains("[apply] sleep: before=30 min applied=Never readback=Never result=OK", _log.All);
    }

    [Fact]
    public void OptionalSetting_IsIncludedOnlyWhenTicked()
    {
        var r = Engine().EnterShowMode(new HashSet<string> { "wifi" });
        Assert.True(r.AllOk);
        Assert.Equal("Off", _world["wifi"]);
        Engine().BackToNormal();
        Assert.Equal("On", _world["wifi"]);
    }

    [Fact]
    public void RestoreRunsInReverseOrder_LikeAnUndoStack()
    {
        var order = new List<string>();
        Engine().EnterShowMode(NoOptional);
        Engine().BackToNormal(new Callback(r => order.Add(r.Id)));
        Assert.Equal(["sounds", "display", "sleep"], order);
    }

    // ------------------------------------------------------------ partial failure

    [Fact]
    public void PartialFailure_OneSettingThrows_TheOthersStillApply()
    {
        S("display").FailApply = true;

        var r = Engine().EnterShowMode(NoOptional);

        Assert.False(r.AllOk);
        Assert.Equal(1, r.FailedCount);
        var failed = r.Items.Single(i => i.Result == ItemResult.Failed);
        Assert.Equal("display", failed.Id);
        Assert.Contains("access denied", failed.Reason);
        Assert.NotNull(failed.Error);
        Assert.Equal("Never", _world["sleep"]);
        Assert.Equal("None", _world["sounds"]); // after the failure, still applied
        Assert.Contains("access denied", _log.All); // full exception logged
        Assert.Equal(ShowState.Attention, Engine().GetStatus().State);
    }

    [Fact]
    public void ApplyThatSilentlyDoesNotStick_IsCaughtByReadBack()
    {
        S("sleep").ApplyDoesNotStick = true;
        var r = Engine().EnterShowMode(NoOptional);
        var item = r.Items.Single(i => i.Id == "sleep");
        Assert.Equal(ItemResult.Failed, item.Result);
        Assert.Equal("Read back 30 min, expected Never", item.Reason);
    }

    [Fact]
    public void SettingThatCannotBeRead_IsLeftAlone_BecauseItCouldNotBeRestored()
    {
        S("sounds").FailRead = true;
        var r = Engine().EnterShowMode(NoOptional);
        Assert.Equal(ItemResult.Failed, r.Items.Single(i => i.Id == "sounds").Result);
        Assert.Empty(S("sounds").Calls);
        Assert.Equal("Windows Default", _world["sounds"]);
        Assert.Null(Store.Load()!.Find("sounds"));
        Assert.Equal("Never", _world["sleep"]);
    }

    [Fact]
    public void SnapshotCannotBeSaved_NothingIsChanged()
    {
        // A file where the data folder should be makes the save fail.
        var blocked = Path.Combine(_dir.Path, "blocked");
        File.WriteAllText(blocked, "");
        var engine = new ShowEngine(_settings, new SnapshotStore(Path.Combine(blocked, "sub")), _log);

        var r = engine.EnterShowMode(NoOptional);

        Assert.Equal(RunOutcome.Aborted, r.Outcome);
        Assert.Equal(_original, _world);
        Assert.All(_settings, s => Assert.Empty(s.Calls));
    }

    [Fact]
    public void PartialRestoreFailure_KeepsSnapshot_AndRetryFinishesTheJob()
    {
        Engine().EnterShowMode(NoOptional);
        S("display").FailRestore = true;

        var first = Engine().BackToNormal();
        Assert.False(first.AllOk);
        Assert.True(Store.Exists);                // kept for retry
        Assert.Equal("30 min", _world["sleep"]);  // the others were still restored
        Assert.Equal("Never", _world["display"]);

        S("display").FailRestore = false;
        var retry = Engine().BackToNormal();
        Assert.True(retry.AllOk);
        Assert.Equal(_original, _world);
        Assert.False(Store.Exists);
    }

    // ------------------------------------------------------------ existing snapshot

    [Fact]
    public void ExistingSnapshot_EnteringAgainDoesNotOverwriteTheOriginals()
    {
        Engine().EnterShowMode(NoOptional);
        var firstJson = File.ReadAllText(Store.SnapshotPath);

        // Something (e.g. Windows Update) puts one setting back, then Enter is pressed again.
        _world["display"] = "10 min";
        var again = Engine().EnterShowMode(NoOptional);

        Assert.True(again.AllOk);
        Assert.Equal("Never", _world["display"]);
        Assert.Equal(firstJson, File.ReadAllText(Store.SnapshotPath)); // untouched
        Assert.Equal("30 min", Store.Load()!.Find("sleep")!.Value);  // not "Never"

        Engine().BackToNormal();
        Assert.Equal(_original, _world);
    }

    [Fact]
    public void ExistingSnapshot_TickingAnOptionalSettingLater_AddsOnlyThatItem()
    {
        Engine().EnterShowMode(NoOptional);
        Engine().EnterShowMode(new HashSet<string> { "wifi" });

        var snap = Store.Load()!;
        Assert.Equal("On", snap.Find("wifi")!.Value);
        Assert.Equal("30 min", snap.Find("sleep")!.Value);
        Assert.Equal("Off", _world["wifi"]);

        Engine().BackToNormal();
        Assert.Equal(_original, _world);
    }

    // ------------------------------------------------------------ missing snapshot

    [Fact]
    public void MissingSnapshot_BackToNormalReportsIt_AndChangesNothing()
    {
        Engine().EnterShowMode(NoOptional);
        File.Delete(Store.SnapshotPath);

        var r = Engine().BackToNormal();

        Assert.Equal(RunOutcome.NoSnapshot, r.Outcome);
        Assert.Equal("Never", _world["sleep"]);
        Assert.All(_settings, s => Assert.DoesNotContain("restore", s.Calls));
    }

    [Fact]
    public void MissingSnapshot_RestoreWindowsDefaults_UsesDefaultsAndSkipsUnknowns()
    {
        S("sleep").Default = "Windows default";
        S("sounds").Default = "Windows Default";
        Engine().EnterShowMode(NoOptional);
        File.Delete(Store.SnapshotPath);

        var r = Engine().RestoreWindowsDefaults();

        Assert.True(r.AllOk);
        Assert.Equal("Windows default", _world["sleep"]);
        Assert.Equal("Windows Default", _world["sounds"]);
        Assert.Equal(ItemResult.Skipped, r.Items.Single(i => i.Id == "display").Result);
        Assert.Equal("Never", _world["display"]);
    }

    [Fact]
    public void DamagedSnapshot_EnterRefusesToChangeAnything()
    {
        File.WriteAllText(Store.SnapshotPath, "{ not json");
        var r = Engine().EnterShowMode(NoOptional);
        Assert.Equal(RunOutcome.Aborted, r.Outcome);
        Assert.Equal(_original, _world);
        Assert.Equal("{ not json", File.ReadAllText(Store.SnapshotPath)); // never overwritten
        Assert.Equal(ShowState.Attention, Engine().GetStatus().State);
    }

    [Fact]
    public void DamagedSnapshot_BackToNormalOffersDefaults_WhichMoveTheDamagedFileAside()
    {
        foreach (var s in _settings) s.Default = "default";
        File.WriteAllText(Store.SnapshotPath, "{ not json");

        Assert.Equal(RunOutcome.NoSnapshot, Engine().BackToNormal().Outcome);
        Assert.True(Engine().RestoreWindowsDefaults().AllOk);

        Assert.False(Store.Exists);
        Assert.Contains(Directory.GetFiles(Store.ArchiveDir), f => f.EndsWith("-damaged.json"));
    }

    // ------------------------------------------------------------ crash / reboot

    [Fact]
    public void CrashMidApply_ANewSessionSeesAttention_AndRestoresEverything()
    {
        var applied = 0;
        // The app dies after the first setting is applied (power cut, crash, reboot).
        Assert.Throws<SimulatedCrash>(() =>
            Engine().EnterShowMode(NoOptional, new Callback(_ => { if (++applied == 1) throw new SimulatedCrash(); })));
        Assert.Equal("Never", _world["sleep"]);
        Assert.Equal("10 min", _world["display"]); // never reached

        // Next launch: fresh objects, only the files on disk survive.
        var fresh = NewSettings();
        var engine = Engine(fresh);
        Assert.Equal(ShowState.Attention, engine.GetStatus().State);

        var r = engine.BackToNormal();
        Assert.True(r.AllOk);
        Assert.Equal(_original, _world);
        Assert.False(Store.Exists);
    }

    [Fact]
    public void CrashMidApply_EnteringAgainFinishesTheJob_WithoutLosingOriginals()
    {
        Assert.Throws<SimulatedCrash>(() =>
            Engine().EnterShowMode(NoOptional, new Callback(_ => throw new SimulatedCrash())));

        var engine = Engine(NewSettings());
        Assert.True(engine.EnterShowMode(NoOptional).AllOk);
        Assert.Equal(ShowState.Show, engine.GetStatus().State);
        Assert.True(engine.BackToNormal().AllOk);
        Assert.Equal(_original, _world);
    }

    // ------------------------------------------------------------ status, drift, fix

    [Fact]
    public void Drift_ShowsAttention_AndFixReappliesJustThatItem()
    {
        Engine().EnterShowMode(NoOptional);
        _world["sounds"] = "Windows Default"; // drifted

        var status = Engine().GetStatus();
        Assert.Equal(ShowState.Attention, status.State);
        var bad = status.Items.Single(i => i.Result == ItemResult.Failed);
        Assert.Equal("sounds", bad.Id);
        Assert.Equal("Changed back to Windows Default", bad.Reason);

        foreach (var s in _settings) s.Calls.Clear();
        Assert.True(Engine().Fix("sounds").AllOk);
        Assert.Equal(["apply"], S("sounds").Calls);
        Assert.Empty(S("sleep").Calls);
        Assert.Equal(ShowState.Show, Engine().GetStatus().State);
    }

    [Fact]
    public void Fix_OutsideShowMode_DoesNothing()
    {
        var r = Engine().Fix("sleep");
        Assert.Equal(RunOutcome.Aborted, r.Outcome);
        Assert.False(Store.Exists);
        Assert.Equal(_original, _world);
    }

    [Fact]
    public void UnknownSettingInSnapshot_FailsRestore_AndKeepsTheSnapshot()
    {
        Engine().EnterShowMode(NoOptional);
        var snap = Store.Load()!;
        snap.Items.Add(new SnapshotItem { Id = "from.future.version", Name = "Future", Value = "x", SavedAt = DateTimeOffset.Now });
        Store.Save(snap);

        var r = Engine().BackToNormal();

        Assert.False(r.AllOk);
        Assert.Equal(_original, _world); // the known ones were still restored
        Assert.True(Store.Exists);
    }

    // ------------------------------------------------------------ dry run

    [Fact]
    public void DryRun_ReadsAndLogsButChangesNothing()
    {
        var r = Engine(dryRun: true).EnterShowMode(NoOptional);
        Assert.All(r.Items, i => Assert.Equal(ItemResult.Skipped, i.Result));
        Assert.Equal(_original, _world);
        Assert.False(Store.Exists);
        Assert.All(_settings, s => Assert.Empty(s.Calls));
        Assert.Contains("[dry run] sleep: would change 30 min → Never", _log.All);
    }

    [Fact]
    public void DryRun_BackToNormal_KeepsTheSnapshot()
    {
        Engine().EnterShowMode(NoOptional);
        var r = Engine(dryRun: true).BackToNormal();
        Assert.Equal(RunOutcome.Completed, r.Outcome);
        Assert.True(Store.Exists);
        Assert.Equal("Never", _world["sleep"]);
    }

    // ------------------------------------------------------------ self-test capture

    [Fact]
    public void Capture_BeforeAndAfterARoundTrip_HasNoDifferences()
    {
        var engine = Engine();
        var before = engine.Capture();
        engine.EnterShowMode(new HashSet<string> { "wifi" });
        Assert.NotEmpty(StateDiff.Compare(before, engine.Capture()));
        engine.BackToNormal();
        Assert.Empty(StateDiff.Compare(before, engine.Capture()));
    }
}
