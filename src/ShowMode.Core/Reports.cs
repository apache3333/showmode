namespace ShowMode.Core;

public enum ItemResult { Ok, Failed, Skipped }

public enum ItemAction { Apply, Restore, RestoreDefault, Verify }

/// <summary>The outcome for one setting in one run, as shown in the results list.</summary>
public sealed record ItemReport(
    string Id,
    string DisplayName,
    ItemAction Action,
    ItemResult Result,
    string Reason,
    string? Before = null,
    string? Target = null,
    string? ReadBack = null,
    Exception? Error = null);

public enum RunOutcome
{
    /// <summary>Every item was attempted; check each item's result.</summary>
    Completed,
    /// <summary>Back to Normal found no snapshot. Offer "Restore Windows defaults".</summary>
    NoSnapshot,
    /// <summary>Nothing was changed because a precondition failed (e.g. snapshot could not be saved).</summary>
    Aborted,
}

public sealed record RunReport(ItemAction Action, RunOutcome Outcome, IReadOnlyList<ItemReport> Items, string Message)
{
    public bool AllOk => Outcome == RunOutcome.Completed && Items.All(i => i.Result != ItemResult.Failed);
    public int FailedCount => Items.Count(i => i.Result == ItemResult.Failed);
}

public enum ShowState
{
    /// <summary>No snapshot: Show Mode is not active.</summary>
    Normal,
    /// <summary>Snapshot present and every setting verifies.</summary>
    Show,
    /// <summary>Snapshot present (or unreadable) but something has drifted or failed.</summary>
    Attention,
}

public sealed record StatusReport(ShowState State, IReadOnlyList<ItemReport> Items, string Message);
