using System.Text;

namespace ShowMode.Core;

public static class AtomicFile
{
    /// <summary>
    /// Writes the whole file or nothing: the text goes to a temp file in the same folder,
    /// is flushed to disk, and then renamed over the target. A crash at any point leaves
    /// either the old file or the new one, never a half-written one.
    /// </summary>
    public static void WriteAllText(string path, string text)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, Path.GetFileName(path) + ".tmp");
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            var bytes = new UTF8Encoding(false).GetBytes(text);
            fs.Write(bytes);
            fs.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }
}
