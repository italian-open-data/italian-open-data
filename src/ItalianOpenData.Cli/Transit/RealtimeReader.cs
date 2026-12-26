using System.Text.Json;

namespace ItalianOpenData.Transit;

/// <summary>What an answer of a live feed says of itself, once it is thrown away: no bus, no trip and no position is kept.</summary>
/// <param name="Format">GTFS-RT, the binary one of the standard, or JSON.</param>
/// <param name="DataAt">The newest time in it: of a bus or a trip when they say it, otherwise of the whole answer.</param>
/// <param name="ItemCount">How many buses, trips or notices it has.</param>
public sealed record RealtimeContent(string Format, DateTimeOffset? DataAt, int ItemCount);

/// <summary>
/// Reads just enough of a GTFS-Realtime answer (https://gtfs.org/documentation/realtime/reference/) to know that it is alive:
/// the binary form, or the same in JSON, with the names of the standard or the ones some software gives them ("Entities").
/// </summary>
public static class RealtimeReader
{
    private const string NotRealtime = "the answer is not a GTFS-Realtime feed";

    /// <summary>Stops with <see cref="InvalidDataException"/>, in plain words, when it is something else.</summary>
    /// <param name="now">A time after it is a mistake, and is not believed.</param>
    public static RealtimeContent Read(ReadOnlySpan<byte> answer, DateTimeOffset now)
    {
        var latest = now.AddMinutes(5).ToUnixTimeSeconds();
        var start = answer.StartsWith("\uFEFF"u8) ? answer[3..] : answer;
        var text = start.TrimStart(" \t\r\n"u8);
        return text.StartsWith("{"u8) ? Json(text, latest) : Binary(answer, latest);
    }

    private static DateTimeOffset? Time(long header, long newest) =>
        (newest > 0 ? newest : header) is > 0 and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    // ---- Binary: a message is a list of fields, each with its number, its kind and its value ----

    private static RealtimeContent Binary(ReadOnlySpan<byte> message, long latest)
    {
        var (header, newest, items, seen) = (0L, 0L, 0, false);
        while (!message.IsEmpty)
        {
            var (field, number, bytes) = Next(ref message);
            if (field == 1) // the header, with the version: every feed has it
            {
                while (!bytes.IsEmpty)
                {
                    var (inner, value, version) = Next(ref bytes);
                    seen |= inner == 1 && version.Length is > 0 and < 10 && version[0] is >= (byte)'0' and <= (byte)'9';
                    header = inner == 3 ? Believed(value, latest) : header;
                }
            }
            else if (field == 2)
            {
                items++;
                while (!bytes.IsEmpty)
                {
                    var (inner, _, entity) = Next(ref bytes);
                    if (inner is not (3 or 4)) // a trip, with its time in the field 4; a bus, in the 5
                    {
                        continue;
                    }

                    while (!entity.IsEmpty)
                    {
                        var (last, value, content) = Next(ref entity);
                        newest = last == inner + 1 && content.IsEmpty ? Math.Max(newest, Believed(value, latest)) : newest;
                    }
                }
            }
        }

        return seen ? new RealtimeContent("GTFS-RT", Time(header, newest), items) : throw new InvalidDataException(NotRealtime);
    }

    private static long Believed(long seconds, long latest) => seconds > 0 && seconds <= latest ? seconds : 0;

    private ref struct Field(int number, long value, ReadOnlySpan<byte> bytes)
    {
        private readonly int _number = number;
        private readonly long _value = value;
        private readonly ReadOnlySpan<byte> _bytes = bytes;

        public readonly void Deconstruct(out int number, out long value, out ReadOnlySpan<byte> bytes)
        {
            number = _number;
            value = _value;
            bytes = _bytes;
        }
    }

    private static Field Next(ref ReadOnlySpan<byte> message)
    {
        var key = Number(ref message);
        var field = (int)(key >> 3);
        switch (key & 7)
        {
            case 0:
                return new Field(field, Number(ref message), default);
            case 1:
                Take(ref message, sizeof(long));
                return new Field(field, 0, default);
            case 2:
                return new Field(field, 0, Take(ref message, Number(ref message)));
            case 5:
                Take(ref message, sizeof(int));
                return new Field(field, 0, default);
            default:
                throw new InvalidDataException(NotRealtime);
        }
    }

    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> message, long length)
    {
        if (length < 0 || length > message.Length)
        {
            throw new InvalidDataException(NotRealtime);
        }

        var taken = message[..(int)length];
        message = message[(int)length..];
        return taken;
    }

    private static long Number(ref ReadOnlySpan<byte> message)
    {
        long value = 0;
        for (var i = 0; i < Math.Min(message.Length, 10); i++)
        {
            value |= (long)(message[i] & 0x7F) << (7 * i);
            if (message[i] < 0x80)
            {
                message = message[(i + 1)..];
                return value;
            }
        }

        throw new InvalidDataException(NotRealtime);
    }

    // ---- JSON ----

    private static RealtimeContent Json(ReadOnlySpan<byte> text, long latest)
    {
        try
        {
            using var document = JsonDocument.Parse(text.ToArray());
            var root = document.RootElement;
            if (Member(root, "header") is not { ValueKind: JsonValueKind.Object } header)
            {
                throw new InvalidDataException(NotRealtime);
            }

            var entities = (Member(root, "entity") ?? Member(root, "entities")) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().ToList() : [];
            var newest = entities.Select(e => Math.Max(Stamp(Member(e, "vehicle"), latest), Stamp(Member(e, "trip_update") ?? Member(e, "tripUpdate"), latest))).DefaultIfEmpty(0).Max();
            return new RealtimeContent("JSON", Time(Stamp(header, latest), newest), entities.Count);
        }
        catch (JsonException)
        {
            throw new InvalidDataException(NotRealtime);
        }
    }

    private static JsonElement? Member(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var member in element.EnumerateObject())
            {
                if (member.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return member.Value;
                }
            }
        }

        return null;
    }

    /// <summary>Its time: a number, or the same between quotes, as the standard writes the long ones in JSON.</summary>
    private static long Stamp(JsonElement? element, long latest) =>
        element is { } e && Member(e, "timestamp") is { } value
        && (value.ValueKind == JsonValueKind.Number ? value.TryGetInt64(out var seconds) : long.TryParse(value.ValueKind == JsonValueKind.String ? value.GetString() : null, out seconds))
            ? Believed(seconds, latest) : 0;
}
