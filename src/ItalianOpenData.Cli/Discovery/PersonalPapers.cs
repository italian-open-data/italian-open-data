using System.Text.RegularExpressions;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Discovery;

/// <summary>
/// Papers about one person (a curriculum, a self-declaration) that some municipalities file among the data of a section.
/// Their titles name the person: they are no dataset, and the index keeps nothing of them.
/// </summary>
public static partial class PersonalPapers
{
    public static bool Is(string title) => PaperRegex().IsMatch(title.Replace('_', ' '));

    /// <summary>Drops those found before this rule existed.</summary>
    public static void RemoveFrom(MunicipalityDiscovery municipality)
    {
        foreach (var dataset in municipality.Datasets)
        {
            var removed = dataset.WithoutPeriod.RemoveAll(Is);
            foreach (var edition in dataset.Editions)
            {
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

    [GeneratedRegex(@"\bcurricul(?:um|a)\b|dichiarazion[ei]\s+sostitutiv|atto\s+(?:di|d[ei]\s+la)\s+notoriet|inconferibilit|incompatibilit", RegexOptions.IgnoreCase)]
    private static partial Regex PaperRegex();
}
