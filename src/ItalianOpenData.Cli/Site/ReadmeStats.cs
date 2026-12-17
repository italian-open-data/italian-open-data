using System.Globalization;
using System.Text;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Site;

/// <summary>
/// Keeps the "latest figures" block of README.md and README.it.md up to date, so the aggregate statistics are
/// visible on the repository's main page. Only the text between the two markers is rewritten.
/// </summary>
public static class ReadmeStats
{
    public const string StartMarker = "<!-- iod:stats:start -->";
    public const string EndMarker = "<!-- iod:stats:end -->";

    private sealed record Labels(
        char DecimalSeparator,
        string Heading,
        string Updated,
        string Method,
        string Municipalities,
        string Researched,
        string Of,
        string Published,
        string Missing,
        string NotApplicable,
        string Links,
        string Working,
        string MachineReadable,
        string MachineReadableNote,
        string Municipality,
        string PublicationIndex,
        string CoverageIndex,
        string Census,
        string NotARanking,
        string Survey,
        string SiteLink,
        string SiteLocal,
        string Folder,
        string Closed,
        string ClosedDetail,
        string ClosedMark);

    private static readonly Labels English = new(
        '.',
        "Latest figures",
        "Updated automatically by the update run of",
        "scoring method",
        "Municipalities indexed",
        "Datasets researched",
        "of",
        "Published",
        "Missing",
        "Not applicable",
        "Links checked",
        "working",
        "Machine-readable files",
        "of working links (CSV, JSON, XML, GTFS…)",
        "Municipality",
        "Publication index",
        "Coverage index",
        "Census",
        "In alphabetical order: municipalities of different size, and with different shares researched, are not comparable. 🏆 **[Rankings]({0})**: category A only, same size, full research only.",
        "**Platform survey** ({0} municipalities): platform recognised for {1}, robots.txt forbids automated access for {2}, website unreachable from the cloud for {3} → [details](survey/README.md)",
        "📊 **[Open the statistics page]({0})**: charts, history and all the data as open data.",
        "📊 The statistics page is published on GitHub Pages by the update run (local build: `site/index.html`).",
        "",
        "Closed to robots",
        "their website or Amministrazione trasparente cannot be read by a program: their data score 0",
        "🔒 closed to robots: what nobody could research there scores 0 (method v0.2).");

    private static readonly Labels Italian = new(
        ',',
        "Gli ultimi numeri",
        "Aggiornati automaticamente dal giro di aggiornamento del",
        "metodo di punteggio",
        "Comuni indicizzati",
        "Dataset censiti",
        "su",
        "Pubblicati",
        "Mancanti",
        "Non applicabili",
        "Link controllati",
        "funzionanti",
        "File leggibili da una macchina",
        "dei link funzionanti (CSV, JSON, XML, GTFS…)",
        "Comune",
        "Indice di pubblicazione",
        "Indice di copertura",
        "Censimento",
        "In ordine alfabetico: comuni di dimensione diversa, e censiti in misura diversa, non sono confrontabili. 🏆 **[Classifiche]({0})**: solo categoria A, stessa dimensione, solo comuni censiti per intero.",
        "**Censimento delle piattaforme** ({0} comuni): piattaforma riconosciuta per {1}, il robots.txt vieta l'accesso automatico per {2}, sito irraggiungibile dal cloud per {3} → [dettagli](survey/README.md)",
        "📊 **[Apri la pagina delle statistiche]({0})**: grafici, storico e tutti i dati in formato aperto.",
        "📊 La pagina delle statistiche è pubblicata su GitHub Pages dal giro di aggiornamento (copia locale: `site/it/index.html`).",
        "it/",
        "Chiusi ai robot",
        "il sito o l'Amministrazione trasparente non è leggibile da un programma: i loro dati valgono 0",
        "🔒 chiuso ai robot: ciò che lì nessuno ha potuto censire vale 0 (metodo v0.2).");

    /// <summary>Rewrites the block in each README that has the markers; returns the files changed.</summary>
    public static IReadOnlyList<string> Update(string root, Aggregates aggregates, SurveyFile? survey, string? siteUrl)
    {
        var written = new List<string>();
        foreach (var (file, labels) in new[] { ("README.md", English), ("README.it.md", Italian) })
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path))
            {
                continue;
            }

            var text = File.ReadAllText(path);
            var updated = Replace(text, Block(aggregates, survey, siteUrl, labels));
            if (updated is not null && updated != text)
            {
                File.WriteAllText(path, updated, new UTF8Encoding(false));
                written.Add(file);
            }
        }

        return written;
    }

    /// <summary>The text with the block between the markers replaced, or null if the markers are missing.</summary>
    internal static string? Replace(string text, string block)
    {
        var start = text.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = text.IndexOf(EndMarker, StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            return null;
        }

        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return string.Concat(
            text.AsSpan(0, start + StartMarker.Length),
            newline,
            block.Replace("\n", newline, StringComparison.Ordinal),
            text.AsSpan(end));
    }

    /// <summary>
    /// The address of the GitHub Pages site: IOD_SITE_URL if set, otherwise derived from GITHUB_REPOSITORY
    /// (owner/repo → https://owner.github.io/repo/), as it is inside GitHub Actions; null when running locally.
    /// </summary>
    public static string? SiteUrl()
    {
        var explicitUrl = Environment.GetEnvironmentVariable("IOD_SITE_URL");
        if (!string.IsNullOrEmpty(explicitUrl))
        {
            return explicitUrl;
        }

        return PagesUrl(Environment.GetEnvironmentVariable("GITHUB_REPOSITORY"));
    }

    internal static string? PagesUrl(string? repository)
    {
        var parts = repository?.Split('/');
        if (parts is not [{ Length: > 0 } owner, { Length: > 0 } repo])
        {
            return null;
        }

        owner = owner.ToLowerInvariant();
        return string.Equals(repo, $"{owner}.github.io", StringComparison.OrdinalIgnoreCase)
            ? $"https://{owner}.github.io/"
            : $"https://{owner}.github.io/{repo}/";
    }

    internal static string Block(Aggregates a, SurveyFile? survey, string? siteUrl, string language) =>
        Block(a, survey, siteUrl, language == "it" ? Italian : English);

    private static string Block(Aggregates a, SurveyFile? survey, string? siteUrl, Labels l)
    {
        // InvariantGlobalization is on (AOT): no culture data, so the decimal separator is chosen by hand.
        string N(double value) => value.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', l.DecimalSeparator);
        string Pct(int part, int whole) => whole == 0 ? "–" : N(Math.Round(100.0 * part / whole, 1)) + " %";

        var pairs = a.Municipalities * a.DatasetsInCatalog;
        var researched = pairs - a.ToVerify;
        var machineReadable = a.FormatClasses.GetValueOrDefault("machine_readable");

        var sb = new StringBuilder();
        sb.Append("## ").Append(l.Heading).Append('\n');
        sb.Append('\n');
        sb.Append(CultureInfo.InvariantCulture, $"*{l.Updated} {a.ReferenceDate:yyyy-MM-dd} · {l.Method} v{a.MethodVersion}*\n");
        sb.Append('\n');
        sb.Append("| | |\n|---|---:|\n");
        sb.Append(CultureInfo.InvariantCulture, $"| {l.Municipalities} | **{a.Municipalities}** |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| {l.Researched} | **{researched}** {l.Of} {pairs} ({Pct(researched, pairs)}) |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| {l.Published} · {l.Missing} · {l.NotApplicable} · {l.Closed} | {a.Published} · {a.Missing} · {a.NotApplicable} · {a.Unreadable} |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| {l.Links} | {a.LinksTotal}, {l.Working} **{Pct(a.LinksWorking, a.LinksTotal)}** |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| {l.MachineReadable} | **{Pct(machineReadable, a.LinksWorking)}** {l.MachineReadableNote} |\n");
        var closed = a.MunicipalityScores.Count(m => m.Access is not null);
        sb.Append(CultureInfo.InvariantCulture, $"| {l.Closed} | **{closed}** {l.Of} {a.Municipalities}: {l.ClosedDetail} |\n");
        sb.Append('\n');

        if (a.MunicipalityScores.Count > 0)
        {
            sb.Append(CultureInfo.InvariantCulture, $"| {l.Municipality} | {l.PublicationIndex} | {l.CoverageIndex} | {l.Census} |\n");
            sb.Append("|---|---:|---:|---:|\n");
            foreach (var m in a.MunicipalityScores.OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                sb.Append(CultureInfo.InvariantCulture,
                    $"| {m.Name}{(m.Access is null ? "" : " 🔒")} | {(m.PublicationIndex is { } p ? N(p) : "–")} | {(m.CoverageIndex is { } c ? N(c) : "–")} | {N(m.CensusProgress)} % |\n");
            }

            sb.Append('\n');
            if (closed > 0)
            {
                sb.Append(l.ClosedMark).Append("\n\n");
            }

            var rankings = siteUrl is null ? $"site/{l.Folder}rankings.html" : $"{siteUrl.TrimEnd('/')}/{l.Folder}rankings.html";
            sb.Append(string.Format(CultureInfo.InvariantCulture, l.NotARanking, rankings)).Append("\n\n");
        }

        if (survey is { Municipalities.Count: > 0 })
        {
            var all = survey.Municipalities;
            var recognised = all.Count(e => e.TransparencyPlatform is not null);
            var blocked = all.Count(e => e.Result == Yaml.EnumText.ToSnake(SurveyClass.RobotsBlocked));
            var unreachable = all.Count(e => e.Result == Yaml.EnumText.ToSnake(SurveyClass.WebsiteUnreachable));
            sb.Append(string.Format(CultureInfo.InvariantCulture, l.Survey, all.Count, recognised, blocked, unreachable)).Append('\n');
            sb.Append('\n');
        }

        sb.Append(siteUrl is null ? l.SiteLocal : string.Format(CultureInfo.InvariantCulture, l.SiteLink, $"{siteUrl.TrimEnd('/')}/{l.Folder}")).Append('\n');
        return sb.ToString();
    }
}
