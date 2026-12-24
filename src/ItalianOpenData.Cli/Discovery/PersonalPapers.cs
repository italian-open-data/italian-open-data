using System.Text.RegularExpressions;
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
        return PaperRegex().IsMatch(clean) || PersonRegex().IsMatch(clean) || ProfessionalRegex().IsMatch(clean);
    }

    /// <summary>Drops those found before this rule existed.</summary>
    public static void RemoveFrom(MunicipalityDiscovery municipality)
    {
        foreach (var dataset in municipality.Datasets)
        {
            var removed = dataset.WithoutPeriod.RemoveAll(Is);
            foreach (var edition in dataset.Editions)
            {
                edition.Items.ForEach(i => i.Documents.RemoveAll(d => d.Name is not null && Is(d.Name)));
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

    /// <summary>"arch. Rossi", not "ing. capo".</summary>
    [GeneratedRegex(@"\b(?:[Ii]ng|[Aa]rch|[Aa]vv|[Gg]eom|[Rr]ag|ING|ARCH|AVV|GEOM|RAG)\.\s*\p{Lu}\p{L}+")]
    private static partial Regex ProfessionalRegex();
}
