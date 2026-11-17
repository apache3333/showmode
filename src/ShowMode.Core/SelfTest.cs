using System.Text;

namespace ShowMode.Core;

public sealed record SelfTestResult(bool Passed, string Report);

/// <summary>
/// The --selftest round trip: capture everything, enter Show Mode and verify, go back to
/// normal, capture again, and require the two captures to be identical.
/// </summary>
public static class SelfTest
{
    /// <param name="extraCapture">Extra state outside the settings themselves (e.g. the list of power plans).</param>
    public static SelfTestResult Run(ShowEngine engine, SnapshotStore store, string header,
        Func<IReadOnlyDictionary<string, string>>? extraCapture = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(header).AppendLine();

        if (store.Exists)
        {
            sb.AppendLine("RESULT: NOT RUN. Show Mode is already active. Press Back to Normal first, then run the self-test again.");
            return new SelfTestResult(false, sb.ToString());
        }

        IReadOnlyDictionary<string, string> Capture()
        {
            var all = new Dictionary<string, string>(engine.Capture());
            if (extraCapture is not null)
                foreach (var (k, v) in extraCapture()) all["extra." + k] = v;
            return all;
        }

        var optional = engine.Settings.Where(s => s.Kind == SettingKind.Optional).Select(s => s.Id).ToHashSet();

        var before = Capture();
        var enter = engine.EnterShowMode(optional);
        var during = Capture();
        var status = engine.GetStatus();
        var back = engine.BackToNormal();
        var after = Capture();
        var diff = StateDiff.Compare(before, after);

        var checks = new (string Name, bool Ok)[]
        {
            ("1. Enter Show Mode: every item applied and verified", enter.AllOk),
            ("2. Status straight after: SHOW MODE", status.State == ShowState.Show),
            ("3. Back to Normal: every item restored and verified", back.AllOk),
            ("4. Snapshot archived (not left behind)", !store.Exists),
            ("5. State after the round trip identical to before", diff.Count == 0),
        };
        var passed = checks.All(c => c.Ok);

        sb.AppendLine($"RESULT: {(passed ? "PASS" : "FAIL")}").AppendLine();
        foreach (var (name, ok) in checks) sb.AppendLine($"  [{(ok ? "PASS" : "FAIL")}] {name}");

        Section(sb, "Enter Show Mode", enter.Items);
        Section(sb, "Status check", status.Items);
        Section(sb, "Back to Normal", back.Items);

        sb.AppendLine().AppendLine("--- Differences between before and after (should be none) ---");
        if (diff.Count == 0) sb.AppendLine("  none");
        foreach (var d in diff) sb.AppendLine($"  {d.Id}\n    before: {d.Before}\n    after:  {d.After}");

        sb.AppendLine().AppendLine("--- Raw captures: before / during Show Mode / after ---");
        foreach (var id in before.Keys.Union(during.Keys).Union(after.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            sb.AppendLine($"[{id}]");
            sb.AppendLine($"  before: {before.GetValueOrDefault(id)}");
            sb.AppendLine($"  during: {during.GetValueOrDefault(id)}");
            sb.AppendLine($"  after:  {after.GetValueOrDefault(id)}");
        }
        return new SelfTestResult(passed, sb.ToString());
    }

    private static void Section(StringBuilder sb, string title, IReadOnlyList<ItemReport> items)
    {
        sb.AppendLine().AppendLine($"--- {title} ---");
        foreach (var i in items)
        {
            sb.AppendLine($"  {i.Result,-7} {i.Id}: {i.Reason}");
            if (i.Before is not null || i.ReadBack is not null)
                sb.AppendLine($"          before={i.Before} target={i.Target} readback={i.ReadBack}");
            if (i.Error is not null) sb.AppendLine("          " + i.Error.ToString().Replace("\n", "\n          "));
        }
    }
}
