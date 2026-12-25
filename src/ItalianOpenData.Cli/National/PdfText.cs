using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace ItalianOpenData.National;

/// <summary>
/// The lines of text of a simple PDF file, as a ministry makes from a page of a word processor: enough for a list that is
/// published in no other form. No scanned page, no password, no table put back together. What it cannot read gives no line,
/// and the reader of the list finds out.
/// </summary>
public static partial class PdfText
{
    /// <summary>More than this, once unpacked, is not a list.</summary>
    private const int MaxText = 50 * 1024 * 1024;

    public static List<string> Lines(byte[] file)
    {
        if (!file.AsSpan().StartsWith("%PDF-"u8))
        {
            throw new InvalidDataException("it is not a PDF file");
        }

        var objects = Objects(file);
        var fonts = new Dictionary<int, Dictionary<int, string>>();
        var lines = new List<string>();
        foreach (var page in objects.Values.Where(o => PageType().IsMatch(o.Head)))
        {
            var names = FontsOf(page.Head);
            var content = ContentsOf(page.Head).Select(n => objects.TryGetValue(n, out var part) ? part.Data : null).OfType<string>();
            Read(string.Join('\n', content), names, lines);
        }

        return lines;

        // The name a page gives to each of its fonts, and what the codes of that font stand for.
        Dictionary<string, Dictionary<int, string>> FontsOf(string page)
        {
            var resources = Resources().Match(page) is { Success: true } far && objects.TryGetValue(Number(far), out var shared) ? shared.Head : page;
            var list = FontList().Match(resources) is { Success: true } apart && objects.TryGetValue(Number(apart), out var names) ? names.Head
                : FontsInside().Match(resources) is { Success: true } inside ? inside.Groups[1].Value : string.Empty;
            return NamedReference().Matches(list).DistinctBy(m => m.Groups[1].Value).ToDictionary(m => m.Groups[1].Value, m => CodesOf(int.Parse(m.Groups[2].ValueSpan, CultureInfo.InvariantCulture)), StringComparer.Ordinal);
        }

        Dictionary<int, string> CodesOf(int font)
        {
            if (!fonts.TryGetValue(font, out var codes))
            {
                codes = objects.TryGetValue(font, out var f) && ToUnicode().Match(f.Head) is { Success: true } map && objects.TryGetValue(Number(map), out var table) && table.Data is { } data ? Map(data) : [];
                fonts[font] = codes;
            }

            return codes;
        }
    }

    private static int Number(Match reference) => int.Parse(reference.Groups[1].ValueSpan, CultureInfo.InvariantCulture);

    private static IEnumerable<int> ContentsOf(string page) =>
        Contents().Match(page) is { Success: true } m ? Reference().Matches(m.Groups[1].Value).Select(Number) : [];

    /// <summary>Every object of the file by its number: its dictionary, and what its stream holds. The last one with a number is the good one.</summary>
    private static Dictionary<int, (string Head, string? Data)> Objects(byte[] file)
    {
        var text = Encoding.Latin1.GetString(file);
        var objects = new Dictionary<int, (string Head, string? Data)>();
        var room = MaxText;
        for (var start = ObjectStart().Match(text); start.Success;)
        {
            var from = start.Index + start.Length;
            var end = text.IndexOf("endobj", from, StringComparison.Ordinal);
            var stream = text.IndexOf("stream", from, StringComparison.Ordinal);
            if (end < 0)
            {
                break;
            }

            if (stream < 0 || stream > end)
            {
                objects[Number(start)] = (text[from..end], null);
            }
            else
            {
                // "endobj" can also be among the bytes of a stream: its end comes first.
                var last = text.IndexOf("endstream", stream + 6, StringComparison.Ordinal);
                if (last < 0)
                {
                    break;
                }

                var head = text[from..stream];
                var data = stream + 6;
                data += text[data] == '\r' && text[data + 1] == '\n' ? 2 : text[data] is '\n' or '\r' ? 1 : 0;
                var body = head.Contains("/Image", StringComparison.Ordinal) || head.Contains("/Length1", StringComparison.Ordinal) ? null : Unpack(file.AsMemory(data, last - data), head, ref room);
                objects[Number(start)] = (head, body);
                end = last;
            }

            start = ObjectStart().Match(text, end);
        }

        // A stream can hold other objects: first a pair of numbers for each, which one it is and where it begins.
        foreach (var (head, data) in objects.Values.Where(o => o.Data is not null && o.Head.Contains("/ObjStm", StringComparison.Ordinal)).ToList())
        {
            if (First().Match(head) is not { Success: true } first || Number(first) is var body && body > data!.Length)
            {
                continue;
            }

            var index = data[..body].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1).ToList();
            for (var i = 0; i + 1 < index.Count; i += 2)
            {
                var (from, to) = (body + index[i + 1], i + 3 < index.Count ? body + index[i + 3] : data.Length);
                if (index[i] >= 0 && index[i + 1] >= 0 && from <= to && to <= data.Length)
                {
                    objects.TryAdd(index[i], (data[from..to], null));
                }
            }
        }

        return objects;
    }

    private static string? Unpack(ReadOnlyMemory<byte> bytes, string head, ref int room)
    {
        if (!head.Contains("/Filter", StringComparison.Ordinal))
        {
            return Encoding.Latin1.GetString(bytes.Span);
        }

        if (!head.Contains("/FlateDecode", StringComparison.Ordinal))
        {
            return null;
        }

        using var stream = new ZLibStream(new MemoryStream(bytes.ToArray()), CompressionMode.Decompress);
        using var result = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (stream.Read(buffer) is > 0 and var read)
        {
            room -= read;
            if (room < 0)
            {
                throw new InvalidDataException("the PDF file is too large once unpacked");
            }

            result.Write(buffer, 0, read);
        }

        return Encoding.Latin1.GetString(result.GetBuffer(), 0, (int)result.Length);
    }

    /// <summary>What each code of a font stands for: the letters of a font reduced to the ones in use have numbers of their own.</summary>
    private static Dictionary<int, string> Map(string table)
    {
        var codes = new Dictionary<int, string>();
        foreach (Match block in CharBlock().Matches(table))
        {
            foreach (Match m in CharPair().Matches(block.Groups[1].Value))
            {
                codes[Hex(m.Groups[1].Value)] = Unicode(m.Groups[2].Value, 0);
            }
        }

        foreach (Match block in RangeBlock().Matches(table))
        {
            foreach (Match m in Range().Matches(block.Groups[1].Value))
            {
                var (from, to) = (Hex(m.Groups[1].Value), Hex(m.Groups[2].Value));
                for (var code = from; code <= to && code - from < 65536; code++)
                {
                    codes[code] = Unicode(m.Groups[3].Value, code - from);
                }
            }
        }

        return codes;

        static int Hex(string digits) => int.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value) ? value : 0;

        static string Unicode(string digits, int after)
        {
            var letters = new StringBuilder();
            for (var i = 0; i + 4 <= digits.Length; i += 4)
            {
                letters.Append((char)(Hex(digits.Substring(i, 4)) + (i + 8 > digits.Length ? after : 0)));
            }

            return letters.ToString();
        }
    }

    /// <summary>The text a page draws. A line ends where the page moves to another height.</summary>
    private static void Read(string content, Dictionary<string, Dictionary<int, string>> fonts, List<string> lines)
    {
        var line = new StringBuilder();
        var pending = new StringBuilder();
        var numbers = new List<double>();
        var (codes, name, height) = (new Dictionary<int, string>(), string.Empty, double.NaN);
        for (var i = 0; i < content.Length;)
        {
            var c = content[i];
            if (c == '(')
            {
                Decode(Literal(content, ref i));
            }
            else if (c == '<' && i + 1 < content.Length && content[i + 1] != '<')
            {
                var end = content.IndexOf('>', i);
                end = end < 0 ? content.Length : end;
                var digits = string.Concat(content[(i + 1)..end].Where(char.IsAsciiHexDigit));
                Decode(string.Concat(Enumerable.Range(0, digits.Length / 2).Select(n => (char)byte.Parse(digits.AsSpan(n * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))));
                i = end + 1;
            }
            else if (c == '/' || char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '+' or '\'' or '"' or '*')
            {
                var from = i++;
                while (c is not ('\'' or '"') && i < content.Length && (char.IsAsciiLetterOrDigit(content[i]) || content[i] is '.' or '*' or '-' or '_' or '+'))
                {
                    i++;
                }

                Word(content[from..i]);
            }
            else
            {
                i++;
            }
        }

        End();

        void Word(string word)
        {
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                numbers.Add(number);
                return;
            }

            switch (word)
            {
                case ['/', .. var font]:
                    name = font;
                    break;
                case "Tf":
                    codes = fonts.GetValueOrDefault(name) ?? [];
                    break;
                case "Tj" or "TJ":
                    line.Append(pending);
                    break;
                case "'" or "\"":
                    End();
                    line.Append(pending);
                    break;
                case "T*" or "ET":
                    End();
                    break;
                case "Td" or "TD" when numbers.Count > 0 && numbers[^1] != 0:
                    End();
                    break;
                case "Tm" when numbers.Count > 0:
                    if (numbers[^1] != height)
                    {
                        End();
                    }

                    height = numbers[^1];
                    break;
            }

            pending.Clear();
            numbers.Clear();
        }

        void Decode(string bytes)
        {
            var width = codes.Keys.Any(k => k > 255) ? 2 : 1;
            for (var i = 0; i + width <= bytes.Length; i += width)
            {
                var code = width == 1 ? bytes[i] : (bytes[i] << 8) | bytes[i + 1];
                pending.Append(codes.Count == 0 ? ((char)code).ToString() : codes.GetValueOrDefault(code));
            }
        }

        void End()
        {
            if (line.ToString().Trim() is { Length: > 0 } text)
            {
                lines.Add(text);
            }

            line.Clear();
        }
    }

    /// <summary>A text between brackets, with what a backslash stands for.</summary>
    private static string Literal(string content, ref int i)
    {
        var text = new StringBuilder();
        var depth = 1;
        for (i++; i < content.Length; i++)
        {
            var c = content[i];
            if (c == '\\' && i + 1 < content.Length)
            {
                c = content[++i];
                if (c is >= '0' and <= '7')
                {
                    var (value, digits) = (0, 0);
                    for (; digits < 3 && i < content.Length && content[i] is >= '0' and <= '7'; digits++, i++)
                    {
                        value = (value * 8) + content[i] - '0';
                    }

                    i--;
                    text.Append((char)(value & 255));
                }
                else if (c is not ('\n' or '\r'))
                {
                    text.Append(c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => c });
                }

                continue;
            }

            depth += c == '(' ? 1 : c == ')' ? -1 : 0;
            if (depth == 0)
            {
                i++;
                break;
            }

            text.Append(c);
        }

        return text.ToString();
    }

    [GeneratedRegex(@"(?<!\d)(\d{1,9})\s+\d{1,5}\s+obj\b")]
    private static partial Regex ObjectStart();

    [GeneratedRegex(@"/Type\s*/Page(?![A-Za-z])")]
    private static partial Regex PageType();

    [GeneratedRegex(@"/Contents\s*(\[[^\]]*\]|\d+\s+\d+\s+R)")]
    private static partial Regex Contents();

    [GeneratedRegex(@"/Resources\s+(\d{1,9})\s+\d+\s+R")]
    private static partial Regex Resources();

    [GeneratedRegex(@"/Font\s+(\d{1,9})\s+\d+\s+R")]
    private static partial Regex FontList();

    [GeneratedRegex(@"/Font\s*<<([^>]*)>>")]
    private static partial Regex FontsInside();

    [GeneratedRegex(@"/([^\s/<>\[\]()]+)\s+(\d{1,9})\s+\d+\s+R")]
    private static partial Regex NamedReference();

    [GeneratedRegex(@"(\d{1,9})\s+\d+\s+R")]
    private static partial Regex Reference();

    [GeneratedRegex(@"/ToUnicode\s+(\d{1,9})\s+\d+\s+R")]
    private static partial Regex ToUnicode();

    [GeneratedRegex(@"/First\s+(\d{1,9})")]
    private static partial Regex First();

    [GeneratedRegex(@"beginbfchar(.*?)endbfchar", RegexOptions.Singleline)]
    private static partial Regex CharBlock();

    [GeneratedRegex(@"beginbfrange(.*?)endbfrange", RegexOptions.Singleline)]
    private static partial Regex RangeBlock();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex CharPair();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex Range();
}
