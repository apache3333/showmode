using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShowMode.Core;

public sealed class SnapshotItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Value { get; init; }
    public required DateTimeOffset SavedAt { get; init; }
}

/// <summary>The values every setting had before Show Mode changed it.</summary>
public sealed class Snapshot
{
    public int FormatVersion { get; init; } = 1;
    public required DateTimeOffset CreatedAt { get; init; }
    public string? AppVersion { get; init; }
    public List<SnapshotItem> Items { get; init; } = [];

    public SnapshotItem? Find(string id) => Items.FirstOrDefault(i => i.Id == id);
}

public sealed class SnapshotCorruptException(string path, Exception inner)
    : Exception($"The snapshot file {path} exists but cannot be read: {inner.Message}", inner);

/// <summary>
/// Owns %ProgramData%\ShowMode\snapshot.json. Its presence is what "Show Mode is active" means.
/// </summary>
public sealed class SnapshotStore(string dataDir)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string SnapshotPath => Path.Combine(dataDir, "snapshot.json");
    public string ArchiveDir => Path.Combine(dataDir, "archive");

    public bool Exists => File.Exists(SnapshotPath);

    /// <summary>Returns null if there is no snapshot. Throws <see cref="SnapshotCorruptException"/> if it is unreadable.</summary>
    public Snapshot? Load()
    {
        if (!File.Exists(SnapshotPath)) return null;
        try
        {
            return JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(SnapshotPath), Json)
                   ?? throw new JsonException("File is empty or 'null'.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new SnapshotCorruptException(SnapshotPath, ex);
        }
    }

    public void Save(Snapshot snapshot) => AtomicFile.WriteAllText(SnapshotPath, ToJson(snapshot));

    public static string ToJson(Snapshot snapshot) => JsonSerializer.Serialize(snapshot, Json);

    /// <summary>Moves the snapshot into archive\ with a timestamp. Called only after a fully successful restore.</summary>
    public string Archive(DateTimeOffset now, string suffix = "")
    {
        Directory.CreateDirectory(ArchiveDir);
        var dest = Path.Combine(ArchiveDir, $"snapshot-{now:yyyyMMdd-HHmmss}{suffix}.json");
        for (var n = 2; File.Exists(dest); n++)
            dest = Path.Combine(ArchiveDir, $"snapshot-{now:yyyyMMdd-HHmmss}{suffix}-{n}.json");
        File.Move(SnapshotPath, dest);
        return dest;
    }
}
