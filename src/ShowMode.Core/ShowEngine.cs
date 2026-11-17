namespace ShowMode.Core;

/// <summary>
/// Snapshot, apply, verify, restore. The rules that keep a show safe live here:
/// <list type="bullet">
/// <item>A setting's original value is saved to disk before that setting is changed, and an
///   existing saved value is never overwritten (so re-entering Show Mode can't lose the originals).</item>
/// <item>A setting whose current value can't be read is not changed, because it could not be put back.</item>
/// <item>Every change is read back and checked. One failure never stops the others.</item>
/// <item>The snapshot is archived only when every item restored and verified; otherwise it stays for a retry.</item>
/// </list>
/// Settings are applied in list order and restored in reverse, like an undo stack.
/// </summary>
public sealed class ShowEngine(
    IReadOnlyList<ISetting> settings,
    SnapshotStore store,
    ILog log,
    bool dryRun = false,
    string? appVersion = null,
    Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.Now);

    public IReadOnlyList<ISetting> Settings => settings;
    public bool DryRun => dryRun;

    /// <summary>The settings this run covers: all automated ones plus the optional ones that are ticked.</summary>
    public IReadOnlyList<ISetting> Selected(IReadOnlySet<string> enabledOptional) =>
        settings.Where(s => s.Kind == SettingKind.Automated || enabledOptional.Contains(s.Id)).ToList();

    // ---------------------------------------------------------------- Enter

    public RunReport EnterShowMode(IReadOnlySet<string> enabledOptional, IProgress<ItemReport>? progress = null)
    {
        log.Info($"=== ENTER SHOW MODE{(dryRun ? " (DRY RUN: nothing will be changed)" : "")} ===");
        return Apply(Selected(enabledOptional), progress);
    }

    /// <summary>Re-applies a single setting (the [Fix] button).</summary>
    public RunReport Fix(string id, IProgress<ItemReport>? progress = null)
    {
        var s = settings.FirstOrDefault(x => x.Id == id)
                ?? throw new ArgumentException($"Unknown setting '{id}'", nameof(id));
        log.Info($"=== FIX {id} ===");
        if (!store.Exists)
        {
            // Fixing one item outside Show Mode would leave a one-item "Show Mode" behind.
            log.Warn("Fix ignored: Show Mode is not active.");
            return new RunReport(ItemAction.Apply, RunOutcome.Aborted, [], "Show Mode isn't active, so there is nothing to fix.");
        }
        return Apply([s], progress);
    }

    private RunReport Apply(IReadOnlyList<ISetting> selected, IProgress<ItemReport>? progress)
    {
        Snapshot snapshot;
        try
        {
            var existing = store.Load();
            if (existing is not null)
                log.Info($"Snapshot already exists (created {existing.CreatedAt:yyyy-MM-dd HH:mm:ss}); keeping its saved values and re-applying.");
            snapshot = existing ?? new Snapshot { CreatedAt = _clock(), AppVersion = appVersion };
        }
        catch (SnapshotCorruptException ex)
        {
            log.Error("Refusing to change anything: the existing snapshot can't be read, and overwriting it could lose the original values.", ex);
            return new RunReport(ItemAction.Apply, RunOutcome.Aborted, [],
                "The saved snapshot is damaged, so nothing was changed. Use Back to Normal → Restore Windows defaults, or Export diagnostics.");
        }

        // 1. Record the original value of anything not already in the snapshot.
        var reports = new List<ItemReport>();
        var unreadable = new HashSet<string>();
        var added = 0;
        foreach (var s in selected)
        {
            if (snapshot.Find(s.Id) is not null) continue;
            try
            {
                var value = s.Read();
                snapshot.Items.Add(new SnapshotItem { Id = s.Id, Name = s.DisplayName, Value = value, SavedAt = _clock() });
                added++;
                log.Info($"[snapshot] {s.Id}: {s.Describe(value)}");
            }
            catch (Exception ex)
            {
                unreadable.Add(s.Id);
                log.Error($"[snapshot] {s.Id}: could not read the current value, so it will NOT be changed.", ex);
                var r = new ItemReport(s.Id, s.DisplayName, ItemAction.Apply, ItemResult.Failed,
                    $"Couldn't read the current value, so it was left alone: {ex.Message}", Error: ex);
                reports.Add(r);
                progress?.Report(r);
            }
        }

        // 2. Save the snapshot BEFORE changing anything.
        if (added > 0)
        {
            if (dryRun)
            {
                log.Info($"[dry run] would write snapshot to {store.SnapshotPath}:\n{SnapshotStore.ToJson(snapshot)}");
            }
            else
            {
                try
                {
                    store.Save(snapshot);
                    log.Info($"Snapshot saved to {store.SnapshotPath} ({snapshot.Items.Count} items).");
                }
                catch (Exception ex)
                {
                    log.Error("Could not save the snapshot, so nothing was changed.", ex);
                    return new RunReport(ItemAction.Apply, RunOutcome.Aborted, reports,
                        $"Couldn't save the snapshot, so nothing was changed: {ex.Message}");
                }
            }
        }

        // 3. Apply and verify each one.
        foreach (var s in selected)
        {
            if (unreadable.Contains(s.Id)) continue;
            var r = ApplyOne(s, snapshot.Find(s.Id)!.Value);
            reports.Add(r);
            progress?.Report(r);
        }

        return Finish(ItemAction.Apply, reports);
    }

    private ItemReport ApplyOne(ISetting s, string before)
    {
        if (dryRun)
        {
            log.Info($"[dry run] {s.Id}: would change {s.Describe(before)} → {s.ShowValueText}");
            return new ItemReport(s.Id, s.DisplayName, ItemAction.Apply, ItemResult.Skipped,
                $"Dry run: would set to {s.ShowValueText}", s.Describe(before), s.ShowValueText);
        }
        try
        {
            s.Apply();
            var after = s.Read();
            var ok = s.IsShowState(after);
            var line = $"[apply] {s.Id}: before={s.Describe(before)} applied={s.ShowValueText} readback={s.Describe(after)} result={(ok ? "OK" : "FAILED")}";
            log.Write(ok ? LogLevel.Ok : LogLevel.Error, line);
            return new ItemReport(s.Id, s.DisplayName, ItemAction.Apply, ok ? ItemResult.Ok : ItemResult.Failed,
                ok ? s.ShowValueText : $"Read back {s.Describe(after)}, expected {s.ShowValueText}",
                s.Describe(before), s.ShowValueText, s.Describe(after));
        }
        catch (Exception ex)
        {
            log.Error($"[apply] {s.Id}: before={s.Describe(before)} applied={s.ShowValueText} result=FAILED", ex);
            return new ItemReport(s.Id, s.DisplayName, ItemAction.Apply, ItemResult.Failed, ex.Message,
                s.Describe(before), s.ShowValueText, Error: ex);
        }
    }

    // ---------------------------------------------------------------- Back to Normal

    public RunReport BackToNormal(IProgress<ItemReport>? progress = null)
    {
        log.Info($"=== BACK TO NORMAL{(dryRun ? " (DRY RUN: nothing will be changed)" : "")} ===");
        Snapshot? snapshot;
        try
        {
            snapshot = store.Load();
        }
        catch (SnapshotCorruptException ex)
        {
            log.Error("The snapshot can't be read.", ex);
            return new RunReport(ItemAction.Restore, RunOutcome.NoSnapshot, [],
                "The saved snapshot is damaged, so the original values can't be restored.");
        }
        if (snapshot is null)
        {
            log.Warn($"No snapshot at {store.SnapshotPath}.");
            return new RunReport(ItemAction.Restore, RunOutcome.NoSnapshot, [],
                "There is no saved snapshot, so the original values aren't known.");
        }

        var reports = new List<ItemReport>();
        foreach (var item in RestoreOrder(snapshot))
        {
            var s = settings.FirstOrDefault(x => x.Id == item.Id);
            var r = s is null
                ? Unknown(item)
                : RestoreOne(s, item.Value, ItemAction.Restore);
            reports.Add(r);
            progress?.Report(r);
        }

        var report = Finish(ItemAction.Restore, reports);
        if (dryRun) return report;
        if (report.AllOk)
        {
            var archived = store.Archive(_clock());
            log.Ok($"Everything restored. Snapshot archived to {archived}.");
        }
        else
        {
            log.Warn($"{report.FailedCount} item(s) did not restore. Snapshot KEPT at {store.SnapshotPath} so Back to Normal can be retried.");
        }
        return report;
    }

    /// <summary>
    /// Used only when the snapshot is missing or damaged: puts every setting to its Windows
    /// default where a safe one is known.
    /// </summary>
    public RunReport RestoreWindowsDefaults(IProgress<ItemReport>? progress = null)
    {
        log.Info($"=== RESTORE WINDOWS DEFAULTS{(dryRun ? " (DRY RUN: nothing will be changed)" : "")} ===");
        var reports = new List<ItemReport>();
        foreach (var s in settings.Reverse())
        {
            ItemReport r;
            if (s.WindowsDefault is { } def)
            {
                r = RestoreOne(s, def, ItemAction.RestoreDefault);
            }
            else
            {
                log.Info($"[default] {s.Id}: skipped. {s.NoDefaultReason}");
                r = new ItemReport(s.Id, s.DisplayName, ItemAction.RestoreDefault, ItemResult.Skipped, s.NoDefaultReason);
            }
            reports.Add(r);
            progress?.Report(r);
        }

        var report = Finish(ItemAction.RestoreDefault, reports);
        if (!dryRun && report.AllOk && store.Exists)
        {
            // A damaged snapshot is kept for diagnosis, but moved out of the way.
            var archived = store.Archive(_clock(), "-damaged");
            log.Info($"Damaged snapshot moved to {archived}.");
        }
        return report;
    }

    private ItemReport RestoreOne(ISetting s, string saved, ItemAction action)
    {
        var tag = action == ItemAction.Restore ? "restore" : "default";
        string? before = null;
        try { before = s.Describe(s.Read()); } catch { /* reported below if restore fails too */ }

        if (dryRun)
        {
            log.Info($"[dry run] {s.Id}: would change {before ?? "?"} → {s.Describe(saved)}");
            return new ItemReport(s.Id, s.DisplayName, action, ItemResult.Skipped,
                $"Dry run: would restore {s.Describe(saved)}", before, s.Describe(saved));
        }
        try
        {
            s.Restore(saved);
            var after = s.Read();
            var ok = s.IsRestored(saved, after);
            log.Write(ok ? LogLevel.Ok : LogLevel.Error,
                $"[{tag}] {s.Id}: before={before ?? "?"} applied={s.Describe(saved)} readback={s.Describe(after)} result={(ok ? "OK" : "FAILED")}");
            return new ItemReport(s.Id, s.DisplayName, action, ok ? ItemResult.Ok : ItemResult.Failed,
                ok ? $"Restored: {s.Describe(saved)}" : $"Read back {s.Describe(after)}, expected {s.Describe(saved)}",
                before, s.Describe(saved), s.Describe(after));
        }
        catch (Exception ex)
        {
            log.Error($"[{tag}] {s.Id}: before={before ?? "?"} applied={s.Describe(saved)} result=FAILED", ex);
            return new ItemReport(s.Id, s.DisplayName, action, ItemResult.Failed, ex.Message, before, s.Describe(saved), Error: ex);
        }
    }

    private ItemReport Unknown(SnapshotItem item, bool logIt = true)
    {
        if (logIt) log.Error($"[restore] {item.Id}: the snapshot has a setting this version of the app doesn't know. Saved value: {item.Value}");
        return new ItemReport(item.Id, item.Name, ItemAction.Restore, ItemResult.Failed,
            "This version of the app doesn't know how to restore this setting.", Target: item.Value);
    }

    /// <summary>Reverse of the registered order; anything unrecognised goes last.</summary>
    private IEnumerable<SnapshotItem> RestoreOrder(Snapshot snapshot)
    {
        var known = settings.Select(s => s.Id).ToList();
        return snapshot.Items
            .OrderBy(i => known.IndexOf(i.Id) is var idx and >= 0 ? known.Count - idx : int.MaxValue);
    }

    // ---------------------------------------------------------------- Status

    /// <summary>Works out the status from the snapshot file plus a live check of every setting in it.</summary>
    /// <param name="logDetails">False for the every-few-seconds refresh, so an ongoing drift isn't logged over and over.</param>
    public StatusReport GetStatus(bool logDetails = true)
    {
        Snapshot? snapshot;
        try
        {
            snapshot = store.Load();
        }
        catch (SnapshotCorruptException ex)
        {
            if (logDetails) log.Error("Status: the snapshot can't be read.", ex);
            return new StatusReport(ShowState.Attention, [], "The saved snapshot is damaged.");
        }
        if (snapshot is null)
            return new StatusReport(ShowState.Normal, [], "Show Mode is off.");

        var items = new List<ItemReport>();
        foreach (var item in snapshot.Items)
        {
            var s = settings.FirstOrDefault(x => x.Id == item.Id);
            if (s is null) { items.Add(Unknown(item, logDetails) with { Action = ItemAction.Verify }); continue; }
            items.Add(VerifyOne(s, logDetails));
        }
        var bad = items.Count(i => i.Result == ItemResult.Failed);
        return bad == 0
            ? new StatusReport(ShowState.Show, items, "Everything checks out.")
            : new StatusReport(ShowState.Attention, items, $"{bad} setting{(bad == 1 ? " has" : "s have")} drifted or failed.");
    }

    private ItemReport VerifyOne(ISetting s, bool logDetails)
    {
        try
        {
            var now = s.Read();
            var ok = s.IsShowState(now);
            if (!ok && logDetails) log.Warn($"[verify] {s.Id}: drifted. Now {s.Describe(now)}, expected {s.ShowValueText}");
            return new ItemReport(s.Id, s.DisplayName, ItemAction.Verify, ok ? ItemResult.Ok : ItemResult.Failed,
                ok ? s.ShowValueText : $"Changed back to {s.Describe(now)}", ReadBack: s.Describe(now));
        }
        catch (Exception ex)
        {
            if (logDetails) log.Error($"[verify] {s.Id}: could not read.", ex);
            return new ItemReport(s.Id, s.DisplayName, ItemAction.Verify, ItemResult.Failed, $"Couldn't check: {ex.Message}", Error: ex);
        }
    }

    // ---------------------------------------------------------------- Capture (self-test)

    /// <summary>Reads every registered setting. Used by the self-test to diff before/after.</summary>
    public IReadOnlyDictionary<string, string> Capture()
    {
        var result = new Dictionary<string, string>();
        foreach (var s in settings)
        {
            try { result[s.Id] = s.Read(); }
            catch (Exception ex) { result[s.Id] = $"<unreadable: {ex.Message}>"; }
        }
        return result;
    }

    private RunReport Finish(ItemAction action, List<ItemReport> reports)
    {
        var ok = reports.Count(r => r.Result == ItemResult.Ok);
        var failed = reports.Count(r => r.Result == ItemResult.Failed);
        var skipped = reports.Count(r => r.Result == ItemResult.Skipped);
        var msg = $"{ok} OK, {failed} failed, {skipped} skipped.";
        log.Write(failed == 0 ? LogLevel.Ok : LogLevel.Error, $"=== {action} finished: {msg} ===");
        return new RunReport(action, RunOutcome.Completed, reports, msg);
    }
}
