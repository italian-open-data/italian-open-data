using System.Net.Http.Headers;
using System.Text;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class HttpTextTests
{
    [Theory]
    [InlineData("windows-1252")]
    [InlineData("\"Windows-1252\"")]
    [InlineData("iso-8859-15")]
    public async Task Latin_charsets_net_does_not_carry_are_read_as_latin1(string charset)
    {
        using var content = new ByteArrayContent([(byte)'c', (byte)'i', (byte)'t', (byte)'t', 0xE0]);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = charset };
        Assert.Equal("città", await HttpText.ReadAsync(content, CancellationToken.None));
    }

    [Fact]
    public async Task Unknown_or_missing_charsets_are_read_as_utf8()
    {
        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes("Disallow: /città"));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = "nonsense-42" };
        Assert.Equal("Disallow: /città", await HttpText.ReadAsync(content, CancellationToken.None));
        Assert.Same(Encoding.UTF8, HttpText.EncodingOf(null));
    }
}

public class CrawlDelayTests
{
    [Fact]
    public void Crawl_delay_of_our_group_is_honoured_up_to_the_cap()
    {
        var robots = Checks.RobotsTxt.Parse("User-agent: *\nCrawl-delay: 30\nDisallow: /*/download/\n", "ItalianOpenData");
        Assert.Equal(TimeSpan.FromSeconds(30), robots.CrawlDelay);
        Assert.Equal(TimeSpan.FromSeconds(30), robots.DelayAtLeast(TimeSpan.FromSeconds(2)));
        Assert.False(robots.IsAllowed(new Uri("https://x.it/traspamm/1/download/a.pdf")));

        var slow = Checks.RobotsTxt.Parse("User-agent: *\nCrawl-delay: 3600\n", "ItalianOpenData");
        Assert.Equal(Checks.RobotsTxt.MaxCrawlDelay, slow.CrawlDelay);

        var other = Checks.RobotsTxt.Parse("User-agent: Bingbot\nCrawl-delay: 10\n\nUser-agent: *\nDisallow:\n", "ItalianOpenData");
        Assert.Null(other.CrawlDelay);
        Assert.Equal(TimeSpan.FromSeconds(2), other.DelayAtLeast(TimeSpan.FromSeconds(2)));
    }
}

public class UnknownPlatformRotationTests
{
    [Fact]
    public void An_unknown_platform_is_due_again_when_the_catalog_changes()
    {
        var at = new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);
        var entry = new Survey.SurveyEntry { IstatCode = "078012", Name = "Aprigliano", Result = "unknown_platform", SurveyedAt = at, Reason = "unknown_platform", Failures = 1, PlatformsVersion = "0.3" };
        Assert.Null(Survey.SurveyReasons.Attempt(entry, "0.4"));
        Assert.NotNull(Survey.SurveyReasons.Attempt(entry, "0.3"));

        var known = new Survey.SurveyEntry { IstatCode = "078013", Name = "X", Result = "known_platform", SurveyedAt = at, Reason = "no_adapter" };
        Assert.NotNull(Survey.SurveyReasons.Attempt(known, "0.4"));

        // Its adapter recognised nothing there: with a newer catalog it may be another platform, once.
        Assert.Null(Survey.SurveyReasons.Attempt(known, "0.4", misread: true));
        known.PlatformsVersion = "0.4";
        Assert.NotNull(Survey.SurveyReasons.Attempt(known, "0.4", misread: true));
    }
}
