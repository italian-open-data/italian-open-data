using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>Writes rows in one table with one prepared command, and counts them.</summary>
internal sealed class Rows : IDisposable
{
    private readonly SqliteCommand _command;

    public Rows(SqliteConnection connection, SqliteTransaction transaction, string table, params string[] columns)
    {
        Table = table;
        _command = connection.CreateCommand();
        _command.Transaction = transaction;
        _command.CommandText = $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", columns.Select((_, i) => $"$p{i}"))})";
        for (var i = 0; i < columns.Length; i++)
        {
            _command.Parameters.Add(new SqliteParameter { ParameterName = $"$p{i}" });
        }
    }

    public string Table { get; }

    public long Count { get; private set; }

    public void Add(params ReadOnlySpan<object?> values)
    {
        if (values.Length != _command.Parameters.Count)
        {
            throw new ArgumentException($"{Table}: {values.Length} values for {_command.Parameters.Count} columns");
        }

        for (var i = 0; i < values.Length; i++)
        {
            _command.Parameters[i].Value = values[i] switch
            {
                null => DBNull.Value,
                bool flag => flag ? 1L : 0L,
                DateTimeOffset time => time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                var value => value,
            };
        }

        _command.ExecuteNonQuery();
        Count++;
    }

    public void Dispose() => _command.Dispose();
}

/// <summary>The addresses, each written once. They are found by hash: see the table <c>url</c> in schema.sql.</summary>
internal sealed class UrlTable(Rows rows)
{
    private readonly Dictionary<string, long> _ids = new(StringComparer.Ordinal);

    public long Id(string url)
    {
        if (!_ids.TryGetValue(url, out var id))
        {
            id = _ids.Count + 1;
            _ids[url] = id;
            rows.Add(id, Hash(url), url);
        }

        return id;
    }

    /// <summary>The id of an address already written, or null.</summary>
    public long? Find(string url) => _ids.TryGetValue(url, out var id) ? id : null;

    /// <summary>The first 8 bytes of the SHA-256 of the address, as a signed big-endian integer.</summary>
    public static long Hash(string url)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(url), hash);
        return System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(hash);
    }
}

/// <summary>Compact JSON for the columns that hold a list, readable as it is (accents and slashes are not escaped).</summary>
internal static class JsonColumn
{
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A list of texts; null when it is empty.</summary>
    public static string? List(IReadOnlyCollection<string>? values) => values is null || values.Count == 0 ? null : Write(json =>
    {
        json.WriteStartArray();
        foreach (var value in values)
        {
            json.WriteStringValue(value);
        }

        json.WriteEndArray();
    });

    /// <summary>As <see cref="List"/>, where an empty list says something else than none: asked, and nothing answered.</summary>
    public static string? ListOrEmpty(IReadOnlyCollection<string>? values) => values is { Count: 0 } ? "[]" : List(values);

    /// <summary>Flags by name, null for unknown; null when there are none.</summary>
    public static string? Flags(IReadOnlyDictionary<string, bool?> values) => values.Count == 0 ? null : Write(json =>
    {
        json.WriteStartObject();
        foreach (var (name, value) in values.OrderBy(v => v.Key, StringComparer.Ordinal))
        {
            if (value is null)
            {
                json.WriteNull(name);
            }
            else
            {
                json.WriteBoolean(name, value.Value);
            }
        }

        json.WriteEndObject();
    });

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, Options))
        {
            write(json);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
