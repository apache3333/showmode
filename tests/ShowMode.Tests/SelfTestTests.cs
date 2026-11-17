using ShowMode.Core;

namespace ShowMode.Tests;

public sealed class SelfTestTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeWorld _world = new() { ["a"] = "1", ["b"] = "2", ["wifi"] = "On" };
    public void Dispose() => _dir.Dispose();

    private (ShowEngine, SnapshotStore, List<FakeSetting>) Make()
    {
        var settings = new List<FakeSetting> { new(_world, "a", "x"), new(_world, "b", "y"), new(_world, "wifi", "Off", SettingKind.Optional) };
        var store = new SnapshotStore(_dir.Path);
        return (new ShowEngine(settings, store, new ListLog()), store, settings);
    }

    [Fact]
    public void CleanRoundTrip_Passes_AndCoversOptionalSettings()
    {
        var (engine, store, settings) = Make();
        var r = SelfTest.Run(engine, store, "header");
        Assert.True(r.Passed, r.Report);
        Assert.Contains("RESULT: PASS", r.Report);
        Assert.Contains("apply", settings.Single(s => s.Id == "wifi").Calls);
    }

    [Fact]
    public void RestoreThatLeavesSomethingBehind_Fails_AndShowsTheDifference()
    {
        var (engine, store, _) = Make();
        var leftover = "none";
        var r = SelfTest.Run(engine, store, "header", () =>
        {
            var now = new Dictionary<string, string> { ["plans"] = leftover };
            leftover = "Show Mode plan"; // appears during the test and never goes away
            return now;
        });
        Assert.False(r.Passed);
        Assert.Contains("[FAIL] 5.", r.Report);
        Assert.Contains("extra.plans", r.Report);
    }

    [Fact]
    public void RefusesToRunWhileShowModeIsActive()
    {
        var (engine, store, settings) = Make();
        engine.EnterShowMode(new HashSet<string>());
        foreach (var s in settings) s.Calls.Clear();
        var r = SelfTest.Run(engine, store, "header");
        Assert.False(r.Passed);
        Assert.Contains("NOT RUN", r.Report);
        Assert.All(settings, s => Assert.Empty(s.Calls));
    }
}
