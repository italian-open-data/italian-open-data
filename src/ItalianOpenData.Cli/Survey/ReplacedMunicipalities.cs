using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;

namespace ItalianOpenData.Survey;

/// <summary>
/// A code that IndicePA now gives to another municipality, because one of the two had it by mistake (Caines had the code of
/// Rifiano): what the index has under it is of the wrong one, and is found again from nothing.
/// </summary>
public static class ReplacedMunicipalities
{
    /// <summary>Forgets them, and says which they were. Another name alone, or another IndicePA code alone, is the same municipality;
    /// so is one whose record already has this name, when only the survey took another body for it (Rome).</summary>
    public static IReadOnlyList<string> Forget(IndexData index, IEnumerable<IpaMunicipality> listed)
    {
        var before = index.Survey.Municipalities.ToDictionary(e => e.IstatCode, StringComparer.Ordinal);
        var names = index.Repository.Municipalities.ToDictionary(m => m.Info.IstatCode, m => m.Info.Name, StringComparer.Ordinal);
        var replaced = listed
            .Where(m => before.GetValueOrDefault(m.IstatCode) is { IpaCode: { } code } was
                && !code.Equals(m.IpaCode, StringComparison.OrdinalIgnoreCase) && Slug(was.Name) != Slug(m.Name)
                && !(names.TryGetValue(m.IstatCode, out var name) && Slug(name) == Slug(m.Name)))
            .ToDictionary(m => m.IstatCode, StringComparer.Ordinal);
        if (replaced.Count == 0)
        {
            return [];
        }

        index.Survey.Municipalities.RemoveAll(e => replaced.ContainsKey(e.IstatCode));
        index.Discoveries.Municipalities.RemoveAll(e => replaced.ContainsKey(e.IstatCode));
        index.Repository = new Repository
        {
            Root = index.Repository.Root,
            Catalog = index.Repository.Catalog,
            Municipalities = index.Repository.Municipalities.Select(m => replaced.TryGetValue(m.Info.IstatCode, out var now) ? Anew(m.Info, now) : m).ToList(),
        };
        index.Changed = true;
        return replaced.Values.Select(m => $"{m.IstatCode} {before[m.IstatCode].Name} is now {m.Name}").ToList();
    }

    private static MunicipalityEntry Anew(Municipality was, IpaMunicipality now) => new()
    {
        Info = DiscoveryApplier.NewMunicipality(
            new SurveyEntry { IstatCode = now.IstatCode, Name = now.Name, IpaCode = now.IpaCode, Result = string.Empty, WebsiteListed = now.Website },
            new Areas(was.Province, was.Region),
            population: null),
        Datasets = new Dictionary<string, DatasetRecord>(StringComparer.Ordinal),
    };

    private static string Slug(string name) => Slugs.Of(name, int.MaxValue);
}
