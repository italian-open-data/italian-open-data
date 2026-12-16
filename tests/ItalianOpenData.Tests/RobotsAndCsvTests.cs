using ItalianOpenData.Checks;
using ItalianOpenData.Util;

namespace ItalianOpenData.Tests;

public class RobotsAndCsvTests
{
    private const string Robots = """
        # comment
        User-agent: SomeOtherBot
        Disallow: /

        User-agent: *
        Disallow: /private
        Allow: /private/open
        Disallow: /*.pdf$
        """;

    [Theory]
    [InlineData("/index.html", true)]
    [InlineData("/private/data.csv", false)]
    [InlineData("/private/open/data.csv", true)]
    [InlineData("/files/report.pdf", false)]
    [InlineData("/files/report.pdf?x=1", true)]
    public void Applies_the_longest_matching_rule(string path, bool allowed)
    {
        var robots = RobotsTxt.Parse(Robots, CheckOptions.ProductToken);
        Assert.Equal(allowed, robots.IsAllowed(new Uri("https://example.org" + path)));
    }

    [Fact]
    public void A_group_for_our_bot_replaces_the_generic_one()
    {
        var robots = RobotsTxt.Parse("User-agent: *\nDisallow: /\n\nUser-agent: ItalianOpenDataBot\nDisallow: /tmp\n", CheckOptions.ProductToken);
        Assert.True(robots.IsAllowed(new Uri("https://example.org/data.csv")));
        Assert.False(robots.IsAllowed(new Uri("https://example.org/tmp/x")));
    }

    [Fact]
    public void Empty_disallow_allows_everything() =>
        Assert.True(RobotsTxt.Parse("User-agent: *\nDisallow:\n", CheckOptions.ProductToken).IsAllowed(new Uri("https://example.org/a")));

    [Fact]
    public void Csv_escaping_round_trips()
    {
        string[] fields = ["plain", "with,comma", "with \"quotes\"", "multi\nline", ""];
        var parsed = Csv.Parse(Csv.Line(fields) + "\n");
        Assert.Single(parsed);
        Assert.Equal(fields, parsed[0]);
    }
}
