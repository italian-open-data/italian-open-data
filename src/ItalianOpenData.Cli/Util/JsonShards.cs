using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ItalianOpenData.Util;

/// <summary>
/// A generated JSON file split in parts: one file per key in a folder (scores/latest/072.json…), so that no file
/// outgrows what GitHub accepts (100 MB a file) and a run rewrites only the parts that changed. The folder is the
/// old single file's path without ".json"; that file is read while no part exists yet, and removed at the first write.
/// </summary>
public static class JsonShards
{
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>The folder of the parts that replace <paramref name="legacyFile"/> ("scores/latest.json" → "scores/latest").</summary>
    public static string FolderOf(string legacyFile) => Path.ChangeExtension(legacyFile, null);

    public static bool Exists(string legacyFile) =>
        File.Exists(legacyFile)
        || (Directory.Exists(FolderOf(legacyFile)) && Directory.EnumerateFiles(FolderOf(legacyFile), "*.json").Any());

    /// <summary>Every part, in the order of their keys; the old single file while there are no parts.</summary>
    public static List<T> Read<T>(string legacyFile, JsonTypeInfo<T> info)
    {
        var folder = FolderOf(legacyFile);
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal).ToList()
            : [];
        if (files.Count == 0 && File.Exists(legacyFile))
        {
            files.Add(legacyFile);
        }

        var parts = new List<T>();
        foreach (var file in files)
        {
            using var stream = File.OpenRead(file);
            if (JsonSerializer.Deserialize(stream, info) is { } part)
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>
    /// Writes each part as key.json, removes the parts of keys no longer present and the old single file. A part that
    /// would differ only by its time (read and set by <paramref name="time"/>) is left as it was, and the part
    /// object takes the earlier time back. Returns whether any file changed.
    /// </summary>
    public static bool Write<T>(
        string legacyFile,
        IEnumerable<KeyValuePair<string, T>> parts,
        JsonTypeInfo<T> info,
        (Func<T, DateTimeOffset?> Get, Action<T, DateTimeOffset?> Set)? time = null)
    {
        var folder = FolderOf(legacyFile);
        Directory.CreateDirectory(folder);
        var changed = false;
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, part) in parts)
        {
            var name = key + ".json";
            written.Add(name);
            var path = Path.Combine(folder, name);
            var json = Serialize(part, info);
            if (File.Exists(path))
            {
                var existing = File.ReadAllText(path);
                if (existing == json)
                {
                    continue;
                }

                if (time is { } t && JsonSerializer.Deserialize(existing, info) is { } previous)
                {
                    var now = t.Get(part);
                    t.Set(part, t.Get(previous));
                    if (Serialize(part, info) == existing)
                    {
                        continue;
                    }

                    t.Set(part, now);
                }
            }

            File.WriteAllText(path, json, Utf8);
            changed = true;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            if (!written.Contains(Path.GetFileName(file)))
            {
                File.Delete(file);
                changed = true;
            }
        }

        if (File.Exists(legacyFile))
        {
            File.Delete(legacyFile);
            changed = true;
        }

        return changed;
    }

    public static string Serialize<T>(T part, JsonTypeInfo<T> info) => JsonSerializer.Serialize(part, info) + "\n";

    /// <summary>A stable part key for a text with no natural grouping (a URL): one of 16, "0" to "f".</summary>
    public static string HashKey(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return ((hash ^ (hash >> 16)) & 0xF).ToString("x", System.Globalization.CultureInfo.InvariantCulture);
    }
}
