using System.Text.RegularExpressions;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Survey;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>The two reports kept in git: figures only, since the municipalities are in the database.</summary>
public class ShortReportsTests
{
    private static readonly string Root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;

    private static string Survey()
    {
        var file = new SurveyFile
        {
            Municipalities = [new SurveyEntry { IstatCode = "001272", Name = "Nowhere sul Test", Result = "known_platform", TransparencyPlatform = "parsec" }],
        };
        return SurveyWriter.Report(file, PlatformCatalog.Load(Root, new Diagnostics())!);
    }

    private static string Discoveries()
    {
        var file = new DiscoveryFile
        {
            Municipalities = [new MunicipalityDiscovery { IstatCode = "001272", Name = "Nowhere sul Test", Platform = "parsec" }],
        };
        return DiscoveryWriter.Report(file, RepositoryLoader.LoadCatalog(Root, new Diagnostics())!);
    }

    [Fact]
    public void No_municipality_is_named()
    {
        Assert.DoesNotContain("Nowhere", Survey());
        Assert.DoesNotContain("Nowhere", Discoveries());
    }

    [Fact]
    public void Every_relative_link_leads_to_a_file_of_the_repository()
    {
        Check("survey", Survey());
        Check("discoveries", Discoveries());

        static void Check(string folder, string report)
        {
            foreach (Match link in Regex.Matches(report, @"\]\((?!https?://)([^)#]+)"))
            {
                var path = Path.GetFullPath(Path.Combine(Root, folder, link.Groups[1].Value));
                Assert.True(File.Exists(path) || Directory.Exists(path), $"{folder}/README.md links {link.Groups[1].Value}, which is not in the repository");
            }
        }
    }
}
