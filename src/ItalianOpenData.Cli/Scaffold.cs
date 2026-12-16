using System.Text;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData;

/// <summary>Creates a 'to_verify' record for every catalog entry a municipality does not have yet.</summary>
public static class Scaffold
{
    public static IReadOnlyList<string> Run(Repository repository, MunicipalityEntry municipality)
    {
        var directory = Path.Combine(municipality.Directory, RepoPaths.DatasetsDir);
        Directory.CreateDirectory(directory);
        var created = new List<string>();
        foreach (var expected in repository.Catalog.Datasets)
        {
            if (municipality.Datasets.ContainsKey(expected.Id))
            {
                continue;
            }

            var path = Path.Combine(directory, $"{expected.Id}-{Slug(expected.Title)}.yaml");
            if (File.Exists(path))
            {
                continue;
            }

            File.WriteAllText(path, Template(expected, municipality.Info), new UTF8Encoding(false));
            created.Add(RepoPaths.Relative(repository.Root, path));
        }

        return created;
    }

    internal static string Template(ExpectedDataset expected, Municipality municipality)
    {
        var notApplicable = expected.AppliesWhen != "always" &&
            municipality.Services.TryGetValue(expected.AppliesWhen, out var applies) && applies == false;
        var b = new StringBuilder();
        b.Append("# yaml-language-server: $schema=../../../../../schema/dataset.schema.json\n");
        b.Append($"# {expected.Id} · {expected.Title}");
        b.Append(expected.TitleIt is null ? "\n" : $" ({expected.TitleIt})\n");
        b.Append($"# Frequency: {EnumText.ToSnake(expected.Frequency)} · priority: {EnumText.ToSnake(expected.Priority)}");
        b.Append(expected.LegalBasis is null ? "\n" : $" · legal basis: {expected.LegalBasis}\n");
        if (expected.TypicalSource is not null)
        {
            b.Append($"# Typical source: {expected.TypicalSource}\n");
        }

        b.Append("# Field reference: CONTRIBUTING.md\n");
        b.Append($"expected: {expected.Id}\n");
        b.Append($"status: {(notApplicable ? "not_applicable" : "to_verify")}\n");
        b.Append("holder: null\n");
        b.Append("landing_page: null\n");
        b.Append("license: null\n");
        b.Append("documented: false\n");
        b.Append("editions: []\n");
        b.Append("other_sources: []\n");
        b.Append("curation:\n");
        b.Append("  verified_by: null\n");
        b.Append("  verified_on: null\n");
        b.Append(notApplicable ? $"  notes: \"municipality.yaml: {expected.AppliesWhen} is false\"\n" : "  notes: null\n");
        return b.ToString();
    }

    internal static string Slug(string title)
    {
        var b = new StringBuilder();
        foreach (var c in title.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                b.Append(c);
            }
            else if (b.Length > 0 && b[^1] != '-')
            {
                b.Append('-');
            }

            if (b.Length >= 40)
            {
                break;
            }
        }

        return b.ToString().Trim('-');
    }
}
