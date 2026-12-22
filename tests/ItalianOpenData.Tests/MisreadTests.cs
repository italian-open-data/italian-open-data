using ItalianOpenData.Discovery;

namespace ItalianOpenData.Tests;

public class MisreadTests
{
    [Theory]
    [InlineData(true, "section_unreadable", "section_not_found")]
    [InlineData(false, "section_unreadable", "section_empty")]
    [InlineData(false, "section_unreadable", "found")]
    [InlineData(false)]
    public void A_site_where_the_adapter_recognised_nothing_may_be_another_platform(bool expected, params string[] outcomes)
    {
        var discovery = new MunicipalityDiscovery { IstatCode = "001028", Name = "X", Platform = "halley", Datasets = outcomes.Select(o => new DatasetDiscovery { Dataset = "A01", Outcome = o }).ToList() };

        Assert.Equal(expected, discovery.NothingRecognised);
    }
}
