namespace ShowMode.Core;

public sealed record DiffEntry(string Id, string? Before, string? After);

/// <summary>Compares two captures of every setting. The self-test passes only if this is empty.</summary>
public static class StateDiff
{
    public static IReadOnlyList<DiffEntry> Compare(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after) =>
        before.Keys.Union(after.Keys)
            .Select(id => new DiffEntry(id, before.GetValueOrDefault(id), after.GetValueOrDefault(id)))
            .Where(d => d.Before != d.After)
            .OrderBy(d => d.Id, StringComparer.Ordinal)
            .ToList();
}
