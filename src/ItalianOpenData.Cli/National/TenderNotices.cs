using System.Globalization;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Util;
using ItalianOpenData.Web;

namespace ItalianOpenData.National;

/// <summary>
/// Counts the notices of the municipalities in the tender journal of the European Union (TED), through its open search
/// (https://docs.ted.europa.eu/api/latest/search.html): the calls and the results of the last year. A buyer is known by the tax code of
/// the body, which IndicePA has for every municipality. Only contracts above the European thresholds have to be there.
/// </summary>
public sealed class TenderNotices(PoliteFetcher web)
{
    public const string Call = "tender_call";
    public const string Award = "tender_award";

    /// <summary>How many municipalities a question is about.</summary>
    internal const int Batch = 600;

    /// <summary>The most notices an answer can have.</summary>
    internal const int PageSize = 250;

    /// <summary>The search gives no more than 15,000 notices for a question.</summary>
    private const int MaxPages = 60;

    /// <summary>An answer of 250 notices is 1.1 MB: each comes with its address in 24 languages.</summary>
    private const int MaxBytes = 16 * 1024 * 1024;

    /// <param name="Problem">Null when all of it was read.</param>
    public sealed record Answer(List<NationalCount> Counts, long Bytes, Reason Reason, string? Problem);

    /// <param name="taxCodes">The ISTAT code of each municipality, by the tax code of the body.</param>
    public async Task<Answer> CountAsync(Uri search, IReadOnlyDictionary<string, string> taxCodes, DateOnly since, CancellationToken cancellationToken)
    {
        var counts = new Dictionary<(string Istat, string Kind), int>();
        long bytes = 0;
        foreach (var codes in taxCodes.Keys.Order(StringComparer.Ordinal).Chunk(Batch))
        {
            var asked = codes.ToHashSet(StringComparer.Ordinal);
            for (var (page, seen, total) = (1, 0, 1); seen < total; page++)
            {
                var body = Question(codes, since, page);
                var answer = await web.PostJsonAsync(search, body, MaxBytes, cancellationToken);
                if (!answer.Ok)
                {
                    return new Answer([], bytes, Reasons.OfRequest(answer.Status, answer.Problem), answer.Problem);
                }

                bytes += answer.Content!.Length;
                try
                {
                    using var document = JsonDocument.Parse(answer.Content);
                    var root = document.RootElement;
                    if (root.TryGetProperty("timedOut", out var late) && late.ValueKind == JsonValueKind.True)
                    {
                        return new Answer([], bytes, Reason.ServerError, "the search took too long on its side");
                    }

                    var notices = root.GetProperty("notices");
                    (seen, total) = (seen + notices.GetArrayLength(), root.GetProperty("totalNoticeCount").GetInt32());
                    if (seen < total && (notices.GetArrayLength() == 0 || page == MaxPages))
                    {
                        return new Answer([], bytes, Reason.Unreadable, $"the search has {total} notices and gave {seen}");
                    }

                    foreach (var notice in notices.EnumerateArray())
                    {
                        Add(notice, asked);
                    }
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                {
                    return new Answer([], bytes, Reason.Unreadable, $"the answer of the search cannot be read: {ex.Message}");
                }
            }
        }

        return new Answer(
            counts.Select(c => new NationalCount(c.Key.Istat, c.Key.Kind, c.Value, Code: taxCodes.First(t => t.Value == c.Key.Istat).Key))
                .OrderBy(c => c.IstatCode, StringComparer.Ordinal).ThenBy(c => c.Kind, StringComparer.Ordinal).ToList(),
            bytes, Reason.Ok, null);

        // A notice of several buyers together is of each one of them, once.
        void Add(JsonElement notice, HashSet<string> asked)
        {
            var kind = notice.GetProperty("form-type").GetString() == "result" ? Award : Call;
            foreach (var istat in notice.GetProperty("organisation-identifier-buyer").EnumerateArray().Select(c => c.GetString()!).Where(asked.Contains).Select(c => taxCodes[c]).Distinct(StringComparer.Ordinal))
            {
                counts[(istat, kind)] = counts.GetValueOrDefault((istat, kind)) + 1;
            }
        }
    }

    /// <summary>The question for a page of the notices of these buyers: which buyer and which kind of notice, nothing else.</summary>
    internal static string Question(IEnumerable<string> taxCodes, DateOnly since, int page)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("query", string.Create(CultureInfo.InvariantCulture, $"buyer-country=ITA AND publication-date>={since:yyyyMMdd} AND form-type IN (competition result) AND organisation-identifier-buyer IN ({string.Join(' ', taxCodes)}) SORT BY publication-number"));
            w.WriteStartArray("fields");
            w.WriteStringValue("organisation-identifier-buyer");
            w.WriteStringValue("form-type");
            w.WriteEndArray();
            w.WriteNumber("limit", PageSize);
            w.WriteNumber("page", page);
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
