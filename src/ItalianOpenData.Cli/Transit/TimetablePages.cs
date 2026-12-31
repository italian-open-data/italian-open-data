using ItalianOpenData.Web;

namespace ItalianOpenData.Transit;

/// <summary>The weekly look at the pages where people read the timetables: an operator that redoes its site leaves us with an address that leads nowhere.</summary>
public static class TimetablePages
{
    /// <summary>What was found at an address. A problem when the page is gone; a site that refuses programs, or is down today, is only noted.</summary>
    public sealed record Look(string Address, bool IsProblem, string Says);

    public static async Task<IReadOnlyList<Look>> CheckAsync(TransitCatalog catalog, PoliteFetcher web, CancellationToken cancellationToken) =>
        await Task.WhenAll(catalog.TimetablePages.Values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(a => LookAsync(a, web, cancellationToken)));

    private static async Task<Look> LookAsync(string address, PoliteFetcher web, CancellationToken cancellationToken)
    {
        var url = new Uri(address);
        var page = await web.GetAsync(url, cancellationToken);
        if (page.Status is 404 or 410)
        {
            return new Look(address, true, $"the page is gone: status {page.Status}");
        }

        if (page.FinalUrl is { } final && Site(final) != Site(url))
        {
            return new Look(address, true, $"it leads to another site: {final.Host}");
        }

        return new Look(address, false, page.Ok ? "opens" : $"not looked at: {page.Problem ?? $"status {page.Status}"}");
    }

    /// <summary>"example.it" of "www.example.it".</summary>
    private static string Site(Uri url) => string.Join('.', url.Host.Split('.')[^Math.Min(2, url.Host.Split('.').Length)..]);
}
