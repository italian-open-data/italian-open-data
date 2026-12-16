using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace ItalianOpenData.Yaml;

/// <summary>
/// A thin, reflection-free wrapper over a YAML mapping node. It reads typed values,
/// reports problems with exact line and column, and remembers which keys were read so that
/// unknown keys (usually typos) can be reported.
/// </summary>
internal sealed class YamlMap
{
    private readonly YamlMappingNode _node;
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);

    public YamlMap(YamlMappingNode node, string file, Diagnostics diagnostics)
    {
        _node = node;
        File = file;
        Diagnostics = diagnostics;
    }

    public string File { get; }

    public Diagnostics Diagnostics { get; }

    public Mark Start => _node.Start;

    public int Line => (int)_node.Start.Line;

    public int Column => (int)_node.Start.Column;

    /// <summary>Loads a YAML file whose root must be a mapping. Returns null (and records an error) on failure.</summary>
    public static YamlMap? Load(string path, string displayPath, Diagnostics diagnostics)
    {
        try
        {
            using var reader = System.IO.File.OpenText(path);
            return Parse(reader, displayPath, diagnostics);
        }
        catch (IOException ex)
        {
            diagnostics.Error(displayPath, $"cannot read file: {ex.Message}");
            return null;
        }
    }

    public static YamlMap? Parse(TextReader reader, string displayPath, Diagnostics diagnostics)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(reader);
        }
        catch (YamlException ex)
        {
            diagnostics.Error(displayPath, (int)ex.Start.Line, (int)ex.Start.Column, ex.Message);
            return null;
        }

        if (stream.Documents.Count == 0)
        {
            diagnostics.Error(displayPath, "file is empty");
            return null;
        }

        if (stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            var node = stream.Documents[0].RootNode;
            diagnostics.Error(displayPath, (int)node.Start.Line, (int)node.Start.Column, "the document root must be a mapping (key: value)");
            return null;
        }

        return new YamlMap(root, displayPath, diagnostics);
    }

    public bool Has(string key) => _node.Children.ContainsKey(new YamlScalarNode(key));

    public string? String(string key, bool required = false)
    {
        var node = Get(key, required);
        if (node is null)
        {
            return null;
        }

        if (node is not YamlScalarNode scalar)
        {
            Error(node, $"'{key}' must be a single value");
            return null;
        }

        if (IsNull(scalar))
        {
            if (required)
            {
                Error(node, $"'{key}' is required and cannot be empty");
            }

            return null;
        }

        return scalar.Value;
    }

    public bool? Bool(string key, bool required = false)
    {
        var node = Get(key, required);
        if (node is null)
        {
            return null;
        }

        if (node is YamlScalarNode scalar)
        {
            if (IsNull(scalar))
            {
                return null;
            }

            switch (scalar.Value?.ToLowerInvariant())
            {
                case "true":
                    return true;
                case "false":
                    return false;
            }
        }

        Error(node, $"'{key}' must be true, false or null");
        return null;
    }

    public int? Int(string key, bool required = false)
    {
        var node = Get(key, required);
        if (node is null)
        {
            return null;
        }

        if (node is YamlScalarNode scalar)
        {
            if (IsNull(scalar))
            {
                return null;
            }

            if (scalar.Style == ScalarStyle.Plain &&
                int.TryParse(scalar.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            {
                return value;
            }
        }

        Error(node, $"'{key}' must be a whole number");
        return null;
    }

    public DateOnly? Date(string key, bool required = false)
    {
        var text = String(key, required);
        if (text is null)
        {
            return null;
        }

        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        Error(MarkOf(key), $"'{key}' must be a date in the form YYYY-MM-DD");
        return null;
    }

    public TEnum? Enum<TEnum>(string key, bool required = false)
        where TEnum : struct, System.Enum
    {
        var text = String(key, required);
        if (text is null)
        {
            return null;
        }

        if (EnumText.TryParse<TEnum>(text, out var value))
        {
            return value;
        }

        Error(MarkOf(key), $"'{key}' has invalid value '{text}'; allowed: {string.Join(", ", EnumText.AllowedValues<TEnum>())}");
        return null;
    }

    public YamlMap? Map(string key, bool required = false)
    {
        var node = Get(key, required);
        if (node is null || node is YamlScalarNode s && IsNull(s))
        {
            return null;
        }

        if (node is YamlMappingNode map)
        {
            return new YamlMap(map, File, Diagnostics);
        }

        Error(node, $"'{key}' must be a mapping (key: value)");
        return null;
    }

    public IReadOnlyList<YamlMap> MapList(string key, bool required = false)
    {
        var sequence = Sequence(key, required);
        if (sequence is null)
        {
            return [];
        }

        var result = new List<YamlMap>();
        foreach (var item in sequence.Children)
        {
            if (item is YamlMappingNode map)
            {
                result.Add(new YamlMap(map, File, Diagnostics));
            }
            else
            {
                Error(item, $"every item of '{key}' must be a mapping (key: value)");
            }
        }

        return result;
    }

    public IReadOnlyList<string> StringList(string key, bool required = false)
    {
        var sequence = Sequence(key, required);
        if (sequence is null)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var item in sequence.Children)
        {
            if (item is YamlScalarNode scalar && !IsNull(scalar) && scalar.Value is not null)
            {
                result.Add(scalar.Value);
            }
            else
            {
                Error(item, $"every item of '{key}' must be a single non-empty value");
            }
        }

        return result;
    }

    /// <summary>Reads a mapping of arbitrary keys to booleans (true, false or null).</summary>
    public IReadOnlyDictionary<string, bool?> BoolMap(string key)
    {
        var map = Map(key);
        var result = new Dictionary<string, bool?>(StringComparer.Ordinal);
        if (map is null)
        {
            return result;
        }

        foreach (var name in map.Keys())
        {
            result[name] = map.Bool(name);
        }

        return result;
    }

    public IEnumerable<string> Keys()
    {
        foreach (var entry in _node.Children)
        {
            if (entry.Key is YamlScalarNode scalar && scalar.Value is not null)
            {
                yield return scalar.Value;
            }
        }
    }

    /// <summary>Reports every key that was never read: almost always a typo.</summary>
    public void ReportUnknownKeys()
    {
        foreach (var entry in _node.Children)
        {
            if (entry.Key is YamlScalarNode scalar && scalar.Value is not null && !_read.Contains(scalar.Value))
            {
                Error(entry.Key, $"unknown field '{scalar.Value}'");
            }
        }
    }

    public Mark MarkOf(string key)
    {
        foreach (var entry in _node.Children)
        {
            if (entry.Key is YamlScalarNode scalar && scalar.Value == key)
            {
                return entry.Value.Start;
            }
        }

        return _node.Start;
    }

    public void Error(Mark mark, string message) =>
        Diagnostics.Error(File, (int)mark.Line, (int)mark.Column, message);

    public void Warning(Mark mark, string message) =>
        Diagnostics.Warning(File, (int)mark.Line, (int)mark.Column, message);

    public void Error(string message) => Error(_node.Start, message);

    public void Warning(string message) => Warning(_node.Start, message);

    private void Error(YamlNode node, string message) => Error(node.Start, message);

    private YamlNode? Get(string key, bool required)
    {
        _read.Add(key);
        if (_node.Children.TryGetValue(new YamlScalarNode(key), out var value))
        {
            return value;
        }

        if (required)
        {
            Error(_node.Start, $"missing required field '{key}'");
        }

        return null;
    }

    private YamlSequenceNode? Sequence(string key, bool required)
    {
        var node = Get(key, required);
        if (node is null || node is YamlScalarNode s && IsNull(s))
        {
            return null;
        }

        if (node is YamlSequenceNode sequence)
        {
            return sequence;
        }

        Error(node, $"'{key}' must be a list");
        return null;
    }

    private static bool IsNull(YamlScalarNode scalar) =>
        scalar.Style == ScalarStyle.Plain &&
        (string.IsNullOrEmpty(scalar.Value) || scalar.Value is "~" or "null" or "Null" or "NULL");
}
