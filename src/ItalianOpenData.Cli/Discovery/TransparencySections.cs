using System.Text;
using System.Text.RegularExpressions;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Discovery;

/// <summary>One dataset of the catalog and where it lives in "Amministrazione trasparente".</summary>
public sealed class SectionTarget
{
    public required string Dataset { get; init; }

    /// <summary>"Section > Subsection" paths, the main one first.</summary>
    public required IReadOnlyList<SectionPath> Sections { get; init; }

    /// <summary>Other names of the subsection (normalised), used on any of the sections.</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>Names (normalised) tried only when none of the others is on the portal: they hold a part of the subsection.</summary>
    public IReadOnlyList<string> OrElse { get; init; } = [];

    /// <summary>What a title must also say in the page of a whole section, on portals without the subsection.</summary>
    public Regex? InParent { get; init; }

    public Regex? Include { get; init; }

    public Regex? Exclude { get; init; }

    /// <summary>
    /// What the name of a file must say to be kept. For sections where one publication gathers papers of every kind: a job
    /// competition files its call together with the ranking list, and only the first may be linked.
    /// </summary>
    public Regex? Files { get; init; }

    /// <summary>Only what was published in the last months: a call of years ago is of no use, and its papers are about people.</summary>
    public int? RecentMonths { get; init; }

    /// <summary>Publications name people: keep counts, periods and formats only.</summary>
    public bool PersonalData { get; init; }

    /// <summary>
    /// True if a publication (its title and content) belongs to this dataset: never a paper about one person. Underscores
    /// count as spaces.
    /// </summary>
    public bool Accepts(string text)
    {
        var clean = text.Replace('_', ' ');
        return !PersonalPapers.Is(clean) && (Include is null || Include.IsMatch(clean)) && (Exclude is null || !Exclude.IsMatch(clean));
    }

    /// <summary>
    /// True if a file of an accepted publication may be kept. Where the section mixes calls and people, both its name and the end of
    /// its address are read, and in doubt it stays out; a file without a name goes by the title, if the publication has no other.
    /// </summary>
    public bool AcceptsFile(string title, DiscoveredDocument document, int filesOfPublication)
    {
        var name = Words(document.Name);
        if (PersonalPapers.Is(name) || PersonalPapers.IsAddress(document.Url))
        {
            return false;
        }

        if (Files is null)
        {
            return true;
        }

        var path = document.Url.Split('?', '#')[0];
        var leaf = Words(Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]));
        if (Exclude is not null && (Exclude.IsMatch(name) || Exclude.IsMatch(leaf)))
        {
            return false;
        }

        return Files.IsMatch(name) || Files.IsMatch(leaf) || (name.Length == 0 && filesOfPublication == 1 && Files.IsMatch(Words(title)));
    }

    /// <summary>Whether a publication is recent enough; null when nothing says when it is from.</summary>
    public bool? IsRecent(Publication item, DateOnly today)
    {
        if (RecentMonths is not { } months)
        {
            return true;
        }

        if ((item.PublishedOn ?? item.ClosesOn) is { } date)
        {
            return date >= today.AddMonths(-months);
        }

        return TitleParser.Period(item.Text, PeriodKind.Year, out _) is not { } year ? null
            : year.Year >= today.Year ? true
            : year.Year < today.Year - ((months + 11) / 12) ? false
            : null; // last year: it may be from January or from December
    }

    /// <summary>A file name as words: "bando_istruttore-2026.pdf" is "bando istruttore 2026 pdf".</summary>
    private static string Words(string? text) => text is null ? string.Empty : SeparatorRegex.Replace(text, " ").Trim();

    private static readonly Regex SeparatorRegex = new(@"[_\-+.\s]+", RegexOptions.CultureInvariant);
}

/// <summary>A path in the Allegato 1 tree: the top section and, usually, a subsection (both normalised).</summary>
public sealed record SectionPath(string Section, string? Subsection)
{
    public string Leaf => Subsection ?? Section;

    public static SectionPath Parse(string text)
    {
        var parts = text.Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return new SectionPath(SectionNames.Normalize(parts[0]), parts.Length > 1 ? SectionNames.Normalize(parts[^1]) : null);
    }
}

/// <summary>catalog/transparency-sections.yaml</summary>
public sealed class TransparencySections
{
    public const string FileName = "catalog/transparency-sections.yaml";

    public required string Version { get; init; }

    public required IReadOnlyList<SectionTarget> Targets { get; init; }

    public static TransparencySections? Load(string root, Catalog catalog, Diagnostics diagnostics)
    {
        var map = YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics);
        return map is null ? null : Parse(map, catalog);
    }

    internal static TransparencySections? Parse(YamlMap map, Catalog catalog)
    {
        var version = map.String("version", required: true);
        var targets = new List<SectionTarget>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in map.MapList("datasets", required: true))
        {
            var dataset = item.String("dataset", required: true);
            var sections = item.StringList("sections", required: true);
            var aliases = item.StringList("aliases");
            var orElse = item.StringList("or_else");
            var inParent = Pattern(item, "in_parent");
            var include = Pattern(item, "include");
            var exclude = Pattern(item, "exclude");
            var files = Pattern(item, "files");
            var recent = item.Int("recent_months");
            var personal = item.Bool("personal_data") ?? false;
            item.ReportUnknownKeys();
            if (dataset is null)
            {
                continue;
            }

            if (catalog.Dataset(dataset) is null)
            {
                item.Error(item.MarkOf("dataset"), $"unknown dataset '{dataset}': not in catalog/expected.yaml");
            }

            if (!seen.Add(dataset))
            {
                item.Error(item.MarkOf("dataset"), $"dataset '{dataset}' is listed twice");
            }

            if (sections.Count == 0)
            {
                item.Error(item.MarkOf("dataset"), $"dataset '{dataset}' needs at least one section");
            }

            targets.Add(new SectionTarget
            {
                Dataset = dataset,
                Sections = sections.Select(SectionPath.Parse).ToList(),
                Aliases = aliases.Select(SectionNames.Normalize).ToList(),
                OrElse = orElse.Select(SectionNames.Normalize).ToList(),
                InParent = inParent,
                Include = include,
                Exclude = exclude,
                Files = files,
                RecentMonths = recent,
                PersonalData = personal,
            });
        }

        map.ReportUnknownKeys();
        return version is null || map.Diagnostics.HasErrors ? null : new TransparencySections { Version = version, Targets = targets };
    }

    private static Regex? Pattern(YamlMap item, string key)
    {
        var text = item.String(key);
        if (text is null)
        {
            return null;
        }

        try
        {
            return new Regex(text, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException ex)
        {
            item.Error(item.MarkOf(key), $"invalid regular expression '{text}': {ex.Message}");
            return null;
        }
    }
}

public static partial class SectionNames
{
    /// <summary>
    /// Lowercase, no accents, no punctuation, no "(Del. ANAC 495/2024)" suffix, no "(Apre il link in una nuova scheda)"
    /// for screen readers, single spaces:
    /// "PAGAMENTI DELL'AMMINISTRAZIONE" and "Pagamenti dell’amministrazione" both become "pagamenti dell amministrazione".
    /// </summary>
    public static string Normalize(string text)
    {
        var withoutNote = NewTabNoteRegex().Replace(AnacSuffixRegex().Replace(text, " "), " ");
        var sb = new StringBuilder(withoutNote.Length);
        foreach (var c in withoutNote)
        {
            var folded = Fold(char.ToLowerInvariant(c));
            sb.Append(char.IsLetterOrDigit(folded) ? folded : ' ');
        }

        return OwnerRegex().Replace(string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)), string.Empty);
    }

    /// <summary>
    /// Whether a (normalised) name is that of a section of the law, main or not: inside a section, a link so named is the
    /// menu of the portal and leads to another section.
    /// </summary>
    public static bool IsOfTheLaw(string normalized) => OfTheLaw.Contains(normalized);

    /// <summary>Allegato 1 of D.Lgs. 33/2013, first and second level.</summary>
    private static readonly HashSet<string> OfTheLaw = new(new[]
    {
        "Disposizioni generali", "Piano triennale per la prevenzione della corruzione e della trasparenza", "Atti generali", "Oneri informativi per cittadini e imprese",
        "Organizzazione", "Titolari di incarichi politici, di amministrazione, di direzione o di governo", "Sanzioni per mancata comunicazione dei dati",
        "Rendiconti gruppi consiliari regionali/provinciali", "Articolazione degli uffici", "Telefono e posta elettronica",
        "Consulenti e collaboratori", "Titolari di incarichi di collaborazione o consulenza",
        "Personale", "Titolari di incarichi dirigenziali amministrativi di vertice", "Titolari di incarichi dirigenziali (dirigenti non generali)", "Titolari di incarichi dirigenziali",
        "Dirigenti cessati", "Posizioni organizzative", "Dotazione organica", "Personale non a tempo indeterminato", "Tassi di assenza",
        "Incarichi conferiti e autorizzati ai dipendenti (dirigenti e non dirigenti)", "Incarichi conferiti e autorizzati ai dipendenti", "Contrattazione collettiva", "Contrattazione integrativa", "OIV",
        "Bandi di concorso",
        "Performance", "Sistema di misurazione e valutazione della Performance", "Piano della Performance", "Relazione sulla Performance", "Ammontare complessivo dei premi", "Dati relativi ai premi",
        "Enti controllati", "Enti pubblici vigilati", "Società partecipate", "Enti di diritto privato controllati", "Rappresentazione grafica",
        "Attività e procedimenti", "Tipologie di procedimento", "Dichiarazioni sostitutive e acquisizione d'ufficio dei dati",
        "Provvedimenti", "Provvedimenti organi indirizzo politico", "Provvedimenti dirigenti amministrativi", "Provvedimenti dirigenti", "Controlli sulle imprese",
        "Bandi di gara e contratti",
        "Sovvenzioni, contributi, sussidi, vantaggi economici", "Criteri e modalità", "Atti di concessione",
        "Bilanci", "Bilancio preventivo e consuntivo", "Piano degli indicatori e dei risultati attesi di bilancio",
        "Beni immobili e gestione patrimonio", "Patrimonio immobiliare", "Canoni di locazione o affitto",
        "Controlli e rilievi sull'amministrazione", "Organismi indipendenti di valutazione, nuclei di valutazione o altri organismi con funzioni analoghe",
        "Organi di revisione amministrativa e contabile", "Corte dei conti",
        "Servizi erogati", "Carta dei servizi e standard di qualità", "Class action", "Costi contabilizzati", "Liste di attesa", "Servizi in rete",
        "Pagamenti dell'amministrazione", "Dati sui pagamenti", "Dati sui pagamenti del servizio sanitario nazionale", "Indicatore di tempestività dei pagamenti", "IBAN e pagamenti informatici",
        "Opere pubbliche", "Nuclei di valutazione e verifica degli investimenti pubblici", "Atti di programmazione delle opere pubbliche", "Tempi costi e indicatori di realizzazione delle opere pubbliche",
        "Pianificazione e governo del territorio", "Informazioni ambientali", "Strutture sanitarie private accreditate", "Interventi straordinari e di emergenza",
        "Altri contenuti", "Prevenzione della Corruzione", "Accesso civico", "Accessibilità e Catalogo dei dati, metadati e banche dati", "Dati ulteriori",
    }.Select(Normalize), StringComparer.Ordinal);

    /// <summary>
    /// The name of a section as its address spells it: "/amm-trasparente/tassi-di-assenza/" is "tassi di assenza". For
    /// portals that write a description, or a count, inside the link.
    /// </summary>
    public static string FromAddress(Uri url)
    {
        var last = Uri.UnescapeDataString(url.AbsolutePath.TrimEnd('/').Split('/')[^1]);
        return ApostropheRegex().Replace(Normalize(SlugTailRegex().Replace(last, string.Empty)), "$1 $2");
    }

    /// <summary>The extension and the number that tells two pages of the same name apart ("bilanci-11", "bilanci.html").</summary>
    [GeneratedRegex(@"(?:\.\w{3,5})?$|-\d+(?:\.\w{3,5})?$")]
    private static partial Regex SlugTailRegex();

    /// <summary>"Personale del Comune di Esempio", on the site of a union.</summary>
    [GeneratedRegex(@"(?<=\w) (?:del )?comune di [\w ]+$")]
    private static partial Regex OwnerRegex();

    [GeneratedRegex(@"\b(dell|sull)(amministrazione)\b")]
    private static partial Regex ApostropheRegex();

    /// <summary>Accented letters as their base letter (InvariantGlobalization: no Unicode normalisation data).</summary>
    private static char Fold(char c) => c switch
    {
        'à' or 'á' or 'â' or 'ä' or 'ã' => 'a',
        'è' or 'é' or 'ê' or 'ë' => 'e',
        'ì' or 'í' or 'î' or 'ï' => 'i',
        'ò' or 'ó' or 'ô' or 'ö' or 'õ' => 'o',
        'ù' or 'ú' or 'û' or 'ü' => 'u',
        'ç' => 'c',
        'ñ' => 'n',
        _ => c,
    };

    /// <summary>
    /// True when a link text names the given (normalised) section. Exact only: "Dati sui pagamenti" must not match
    /// "Dati sui pagamenti del Servizio sanitario nazionale"; other wordings go in the map's aliases.
    /// </summary>
    public static bool Matches(string normalizedLinkText, string normalizedName) =>
        normalizedName.Length > 0 && normalizedLinkText == normalizedName;

    [GeneratedRegex(@"\(\s*(?:si\s+)?apr[ei]\b[^)]*\b(?:scheda|finestra)[^)]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NewTabNoteRegex();

    [GeneratedRegex(@"\((?:del\.?|delibera)\s*anac[^)]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnacSuffixRegex();
}
