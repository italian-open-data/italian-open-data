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
}
