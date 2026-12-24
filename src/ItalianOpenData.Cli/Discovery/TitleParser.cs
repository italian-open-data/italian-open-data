using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Model;

namespace ItalianOpenData.Discovery;

/// <summary>Reads the period and the file format from the way Italian municipalities name their publications.</summary>
public static partial class TitleParser
{
    /// <summary>
    /// The period a publication refers to, of the kind the dataset expects; null when the title does not say.
    /// Act dates ("del 30/04/2025") are ignored, so "Delibera del 30/04/2025 - Rendiconto 2024" gives 2024.
    /// </summary>
    public static Period? Period(string text, PeriodKind expected) => Period(text, expected, out _);

    /// <summary>
    /// As <see cref="Period(string, PeriodKind)"/>, but when the dataset expects quarters, semesters or months and
    /// the title only gives a year ("Pagamenti 2025", one file updated through the year), returns that year and
    /// sets <paramref name="coarser"/>.
    /// </summary>
    public static Period? Period(string text, PeriodKind expected, out bool coarser)
    {
        coarser = false;
        var exact = Exact(text, expected);
        if (exact is not null || expected is PeriodKind.Year or PeriodKind.Current)
        {
            return exact;
        }

        var year = Exact(text, PeriodKind.Year);
        coarser = year is not null;
        return year;
    }

    /// <summary>The latest year a title may name as its period: next year (a budget for next year is published now).</summary>
    public static int MaxYear => DateTime.UtcNow.Year + 1;

    /// <summary>The period of exactly the expected kind, with no fallback to the year.</summary>
    public static Period? Exact(string text, PeriodKind expected)
    {
        if (expected == PeriodKind.Current)
        {
            return Model.Period.Current;
        }

        var lower = text.Replace('_', ' ').ToLowerInvariant();
        var clean = ActNumberRegex().Replace(LawDateRegex().Replace(DateRegex().Replace(lower, " "), " "), " ");

        // A number such as "determina n. 2099" is not a year: only years up to next year are periods.
        var yearMatch = YearRegex().Matches(clean).FirstOrDefault(m => int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture) <= MaxYear);
        if (yearMatch is null)
        {
            // "Stock del debito al 31.12.2025": the last day of a quarter, written as a date, is the period.
            var asAt = AsAtRegex().Match(lower);
            return asAt.Success && int.Parse(asAt.Groups[2].ValueSpan, CultureInfo.InvariantCulture) is var end && end <= MaxYear
                ? expected switch
                {
                    PeriodKind.Year => new Period(PeriodKind.Year, end, 0),
                    PeriodKind.Quarter => new Period(PeriodKind.Quarter, end, int.Parse(asAt.Groups[1].Value[^2..].TrimStart('.', '/', '-'), CultureInfo.InvariantCulture) / 3),
                    _ => null,
                }
                : null;
        }

        var year = int.Parse(yearMatch.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        switch (expected)
        {
            case PeriodKind.Year:
                return new Period(PeriodKind.Year, year, 0);

            case PeriodKind.Quarter:
                var quarter = Quarter(clean);
                return quarter is null ? null : new Period(PeriodKind.Quarter, year, quarter.Value);

            case PeriodKind.Semester:
                var semester = Ordinal(SemesterRegex().Match(clean), 2);
                return semester is null ? null : new Period(PeriodKind.Semester, year, semester.Value);

            case PeriodKind.Month:
                var month = MonthRegex().Match(clean);
                return month.Success ? new Period(PeriodKind.Month, year, Array.IndexOf(Months, month.Groups[1].Value) + 1) : null;

            default:
                return null;
        }
    }

    /// <summary>"PDF", "XLSX", "P7M"… from the file name or address; null when there is no extension.</summary>
    public static string? Format(string nameOrUrl)
    {
        var path = nameOrUrl;
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0)
        {
            path = path[..cut];
        }

        var slash = path.LastIndexOf('/');
        var file = slash >= 0 ? path[(slash + 1)..] : path;
        var dot = file.LastIndexOf('.');
        if (dot <= 0 || dot == file.Length - 1)
        {
            return null;
        }

        var extension = file[(dot + 1)..].ToUpperInvariant();
        if (extension.Length > 5 || !extension.All(char.IsLetterOrDigit) || !extension.Any(char.IsLetter) || WebPageExtensions.Contains(extension))
        {
            return null; // getfile.aspx?ref=12 says nothing about the file it serves; "Delibera-del-23.12.2024" has no extension
        }

        return extension;
    }

    private static readonly HashSet<string> WebPageExtensions = new(StringComparer.Ordinal) { "ASPX", "ASP", "PHP", "JSP", "DO", "HTM", "HTML", "SHTML", "CFM" };

    private static readonly string[] Months =
        ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];

    private static int? Quarter(string text)
    {
        var byName = Ordinal(QuarterRegex().Match(text), 4) ?? Ordinal(QuarterAfterRegex().Match(text), 4);
        if (byName is not null)
        {
            return byName;
        }

        // "pagamenti 2025 1 t": the quarter written right after the year with a bare "t".
        var shortForm = YearQuarterRegex().Match(text);
        if (shortForm.Success)
        {
            return shortForm.Groups[1].Value[0] - '0';
        }

        var q = QRegex().Match(text);
        if (q.Success)
        {
            return q.Groups[1].Value[0] - '0';
        }

        // "gennaio-marzo 2025", "luglio/settembre": the quarter ends with the second month.
        var range = MonthRangeRegex().Match(text);
        if (range.Success)
        {
            var end = Array.IndexOf(Months, range.Groups[2].Value) + 1;
            return end % 3 == 0 ? end / 3 : null;
        }

        return null;
    }

    /// <summary>The number in group 1 written as I/II/III/IV, 1–4 or primo…quarto; null if absent or above max.</summary>
    private static int? Ordinal(Match match, int max)
    {
        if (!match.Success)
        {
            return null;
        }

        int? value = match.Groups[1].Value switch
        {
            "i" or "1" or "primo" => 1,
            "ii" or "2" or "secondo" => 2,
            "iii" or "3" or "terzo" => 3,
            "iv" or "4" or "quarto" => 4,
            _ => null,
        };
        return value <= max ? value : null;
    }

    [GeneratedRegex(@"\b\d{1,2}[./-]\d{1,2}[./-](?:19|20)\d{2}\b")]
    private static partial Regex DateRegex();

    /// <summary>"al 31.12.2025", "al 30/6/2026"; not "aggiornato al 31/12/2025", which says when the page was updated.</summary>
    [GeneratedRegex(@"(?<!aggiornat[oiae]\s+)\bal\s+(31[./-]0?3|30[./-]0?6|30[./-]0?9|31[./-]12)[./-](20\d{2})(?!\d)")]
    private static partial Regex AsAtRegex();

    /// <summary>
    /// Numbers of laws and acts, whose year is not the period: "d.lgs. 33/2013", "art. 16 del d.lgs. n. 33/2013",
    /// "delibera n. 9/2022", "l. 190/2012", "C.C. 12/2026".
    /// </summary>
    [GeneratedRegex(@"\b(?:d\.?\s*lgs|d\.?\s*p\.?\s*r|legge|[cg]\.?\s*c|l|n|nr|num)\.?\s*(?:n\.?\s*)?\d{1,4}\s*/\s*(?:19|20)\d{2}(?!\d)|(?<!\d)33\s*/\s*2013(?!\d)")]
    private static partial Regex ActNumberRegex();

    /// <summary>
    /// Laws and decrees cited by their date, which is not the period of the publication: "decreto legge 1° luglio
    /// 2009, n. 78", "legge 3 agosto 2009", "d.lgs. 14 marzo 2013", "dpcm 22 settembre 2014".
    /// </summary>
    [GeneratedRegex(@"\b(?:decreto(?:\s+legge|\s+legislativo|\s+ministeriale|\s+del\s+presidente\s+del(?:la)?\s+(?:repubblica|consiglio\s+dei\s+ministri))?|legge|d\.?\s*l(?:gs)?\.?|d\.?\s*m\.?|d\.?\s*p\.?\s*r\.?|d\.?\s*p\.?\s*c\.?\s*m\.?)\s+(?:del\s+|n\.?\s*\d+\s+del\s+)?\d{1,2}\s*[°º]?\s*(?:gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\s+(?:19|20)\d{2}(?:\s*,?\s*n\.?\s*\d+)?")]
    private static partial Regex LawDateRegex();

    [GeneratedRegex(@"(?<!\d)(20\d{2})(?!\d)")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"\b(iv|iii|ii|i|[1-4]|primo|secondo|terzo|quarto)\s*(?:°|º|\^)?\s*trim(?:estre|\.)?(?![a-z])")]
    private static partial Regex QuarterRegex();

    [GeneratedRegex(@"\btrim(?:estre|\.)?\s*(iv|iii|ii|i|[1-4])\b")]
    private static partial Regex QuarterAfterRegex();

    [GeneratedRegex(@"(?<!\d)20\d{2}\s+([1-4])\s*t(?![a-z0-9])")]
    private static partial Regex YearQuarterRegex();

    [GeneratedRegex(@"(?<![a-z0-9])q([1-4])(?![a-z0-9])")]
    private static partial Regex QRegex();

    [GeneratedRegex(@"(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\s*(?:-|–|/|a|al)\s*(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)")]
    private static partial Regex MonthRangeRegex();

    [GeneratedRegex(@"\b(ii|i|[12]|primo|secondo)\s*(?:°|º|\^)?\s*sem(?:estre|\.)?(?![a-z])")]
    private static partial Regex SemesterRegex();

    [GeneratedRegex(@"\b(gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)\b")]
    private static partial Regex MonthRegex();
}
