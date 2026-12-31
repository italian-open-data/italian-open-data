using System.Text.RegularExpressions;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Discovery;

/// <summary>
/// Papers about people (a curriculum, a self-declaration, an appointment, the ranking list of a competition) that some municipalities file
/// among the data of a section. They name them: they are no dataset, and the index keeps nothing of them.
/// </summary>
public static partial class PersonalPapers
{
    public static bool Is(string title)
    {
        var clean = title.Replace('_', ' ');
        return PaperRegex().IsMatch(clean) || PersonRegex().IsMatch(clean) || ProfessionalRegex().IsMatch(clean) || TaxCodeRegex().IsMatch(clean) || PartyRegex().IsMatch(clean) || PersonNames.Is(title);
    }

    /// <summary>The same for a file of which only the address is known: the name at its end.</summary>
    public static bool IsAddress(string url)
    {
        var path = Uri.UnescapeDataString(url.Split('?', '#')[0].TrimEnd('/'));
        return Is(path[(path.LastIndexOf('/') + 1)..].Replace('+', ' '));
    }

    /// <summary>
    /// The records of the program without the files that are papers about people: a record that is held keeps its files until a second
    /// reading (<see cref="DiscoveryApplier"/>), and these must not wait. A record left without files goes: the findings write it anew.
    /// </summary>
    public static MunicipalityEntry RemoveFrom(MunicipalityEntry municipality)
    {
        static bool Papers(DatasetRecord r) => r.Editions.Any(e => e.Distributions.Any(d => IsAddress(d.Url)));
        if (!municipality.Datasets.Values.Any(r => DiscoveryApplier.MayReplace(r) && Papers(r)))
        {
            return municipality;
        }

        var records = new List<DatasetRecord>();
        foreach (var record in municipality.Datasets.Values)
        {
            if (!DiscoveryApplier.MayReplace(record) || !Papers(record))
            {
                records.Add(record);
                continue;
            }

            var editions = record.Editions
                .Select(e => new Edition { Period = e.Period, Status = e.Status, Distributions = e.Distributions.Where(d => !IsAddress(d.Url)).ToList() })
                .Where(e => e.Distributions.Count > 0)
                .ToList();
            if (editions.Count > 0)
            {
                records.Add(record.With(editions, record.HeldSince));
            }
        }

        return municipality.With(records);
    }

    /// <summary>Drops those found before this rule existed.</summary>
    public static void RemoveFrom(MunicipalityDiscovery municipality)
    {
        foreach (var dataset in municipality.Datasets)
        {
            var removed = dataset.WithoutPeriod.RemoveAll(Is);
            foreach (var edition in dataset.Editions)
            {
                edition.Items.ForEach(i => i.Documents.RemoveAll(d => (d.Name is not null && Is(d.Name)) || IsAddress(d.Url)));
                var items = edition.Items.RemoveAll(i => Is(i.Title));
                edition.ItemCount -= items;
                removed += items;
            }

            if (removed == 0)
            {
                continue;
            }

            dataset.Editions.RemoveAll(e => e.ItemCount == 0);
            if (dataset.Editions.Count == 0 && dataset.WithoutPeriod.Count == 0 && dataset.WithoutPeriodWithheld == 0)
            {
                dataset.Outcome = EnumText.ToSnake(DiscoveryOutcome.NoMatchingItems);
            }
        }
    }

    [GeneratedRegex(@"\bcurricul(?:um|a)\b|\bcv\b|dichiarazion[ei]\s+sostitutiv|atto\s+(?:di|d[ei]\s+la)\s+notoriet|inconferibilit|incompatibilit|\bgraduatori[ae]\b", RegexOptions.IgnoreCase)]
    private static partial Regex PaperRegex();

    /// <summary>
    /// An appointment ("Decreto di nomina del segretario reggente": among the first words, a programme may also appoint
    /// someone), or a title followed by a name ("dott.ssa Rossi", "Sig. Bianchi").
    /// </summary>
    [GeneratedRegex(@"^\W*(?:\w+\W+){0,6}nomin[ae]\b|\ba\s+scav\w+|\breggente\b|\b(?:sig|dott|dr)(?:\.+\s?(?:ssa|ra|ri|or|re)?\.?|\s?(?:ssa|ra))\s*\p{L}{2}|\b(?:signor[aei]?|dottor(?:e|essa)?)\s+\p{L}{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PersonRegex();

    /// <summary>A tax code: the portals for building practices put the applicant's in the names of the files.</summary>
    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z]{6}\d{2}[A-EHLMPRST]\d{2}[A-Z]\d{3}[A-Z](?![A-Z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TaxCodeRegex();

    /// <summary>
    /// The party of a single act: "richiedente Rossi", "eredi Rossi", "proprietà Sigg. Rossi e Bianchi", "ditta Rossi Mario". A firm
    /// with the form of a company in its name ("ditta Rossi S.r.l.") is not a person.
    /// </summary>
    [GeneratedRegex(@"\bsigg\b|\brichiedent[ei]\s*:?\s+\p{L}{3}|\beredi\b|\bditt[ae]\b\s*:?\s*(?:individuale\b|(?!.*(?:\bs\W{0,2}(?:r\W{0,2}l|p\W{0,2}a|n\W{0,2}c|a\W{0,2}s|s)\b|\bsoc\b|societ|cooperativ|\bcoop\b|consorzi|\bgroup\b|\bgmbh\b))(?-i:\p{Lu}))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartyRegex();

    /// <summary>"arch. Rossi", not "ing. capo".</summary>
    [GeneratedRegex(@"\b(?:[Ii]ng|[Aa]rch|[Aa]vv|[Gg]eom|[Rr]ag|ING|ARCH|AVV|GEOM|RAG)\.\s*\p{Lu}\p{L}+")]
    private static partial Regex ProfessionalRegex();
}
