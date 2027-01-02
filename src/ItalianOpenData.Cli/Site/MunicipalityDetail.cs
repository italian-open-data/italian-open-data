using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Site;

/// <summary>
/// Everything we know of the datasets of one municipality, in one compressed JSON file: editions, files, the last check
/// of each. The page of the municipality shows it, and anybody can use it (docs/PLAN.md, "One file per municipality").
/// In the pages it took 71% of the site. It holds addresses, never the documents, and of the publications that name
/// people only how many they are.
/// </summary>
public static class MunicipalityDetail
{
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }; // a file of its own, never inside a page

    /// <summary>The version of the format (docs/MUNICIPALITY-FILE.md): it goes up when a field changes meaning or goes away, not when one is added.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The script that shows the file on the page, with the words of its language.</summary>
    public const string ScriptFile = "detail.js";

    /// <summary>From the root of the site.</summary>
    public static string File(string istatCode) => $"data/municipalities/{istatCode}.json.gz";

    public static byte[] Compressed(SitePages.Inputs input, MunicipalityScore m)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.SmallestSize))
        {
            gzip.Write(Json(input, m));
        }

        return stream.ToArray();
    }

    public static byte[] Json(SitePages.Inputs input, MunicipalityScore m)
    {
        var entry = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode);
        var discovery = input.Discoveries?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode);
        var reading = input.Readings[m.IstatCode];
        var onlyIfAny = (input.Repository?.Catalog.Datasets ?? []).Where(d => d.OnlyIfAny).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var nationalOnly = (input.National?.Sources ?? []).Select(s => s.Dataset).Where(d => d != WasteCalendars.Dataset).ToHashSet(StringComparer.Ordinal); // nobody looks for them on the site of the municipality
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Options))
        {
            w.WriteStartObject();
            w.WriteNumber("schema_version", SchemaVersion);
            w.WriteString("istat", m.IstatCode);
            w.WriteString("name", m.Name);
            w.WriteString("province", m.Province);
            w.WriteString("region", m.Region);
            w.WriteString("size", m.SizeClass);
            var (website, section) = input.Addresses(m.IstatCode, entry?.Info);
            Text(w, "website", website);
            Text(w, "transparency_section", section);
            Outcome(w, reading);
            w.WriteStartArray("datasets");
            foreach (var (place, d) in m.Datasets.Index())
            {
                var record = entry?.Datasets.GetValueOrDefault(d.Id) is { } r && !DatabaseBuilder.IsTemplate(r) ? r : null; // nobody has filled a template in
                w.WriteStartObject();
                w.WriteString("id", d.Id);
                var service = reading.Service(d.Id);
                var lists = reading.National.Where(s => s.List.Dataset == d.Id).ToList();
                var live = d.Id == LiveBuses.Dataset && reading.Buses.Any(b => b.Live.Count > 0);
                w.WriteString("status", lists.Count > 0 || (service is not null || live) && reading.States[place] == DatasetState.Available ? "published" : reading.States[place] == DatasetState.NoneListed && !NationalLists.NoneIsNotAll(d.Id) ? "not_applicable" : d.Status);
                w.WriteString("state", EnumText.ToSnake(reading.States[place]));
                if (!nationalOnly.Contains(d.Id))
                {
                    Text(w, "reason", reading.WhyNotSearched(place));
                }

                if (onlyIfAny.Contains(d.Id))
                {
                    w.WriteBoolean("only_if_any", true);
                }

                w.WriteString("frequency", d.Frequency);
                w.WriteString("priority", d.Priority);
                w.WriteString("holder", d.Holder);
                if (ScoreDisplay.Shown && d.Score is { } score)
                {
                    w.WriteNumber("score", score);
                }

                Text(w, "latest", d.LatestAvailablePeriod);
                Text(w, "expected", lists.Count > 0 ? null : d.ExpectedLatestPeriod); // it is the publisher's list that says what is the latest
                Text(w, "best_format", d.BestFormat);
                var finding = discovery?.Datasets.FirstOrDefault(x => x.Dataset == d.Id);
                if (DirectLink.Of(input, reading, place, entry?.Datasets.GetValueOrDefault(d.Id), finding?.SectionUrls.FirstOrDefault()) is { } link)
                {
                    w.WriteStartObject("link");
                    w.WriteString("url", link.Url);
                    Text(w, "period", link.Period);
                    Text(w, "format", link.Format);
                    w.WriteEndObject();
                }

                Sources.Write(w, Sources.Of(input, reading, place, record, finding?.SectionUrls.FirstOrDefault()));
                if (finding is not null)
                {
                    Search(w, finding, withFiles: record is null);
                }

                if (record is not null)
                {
                    Record(w, record, input.State);
                }

                if (lists.Count > 0)
                {
                    National(w, lists, m);
                }

                if (live)
                {
                    LiveBuses.Write(w, reading.Buses);
                }

                if (service is not null)
                {
                    Service(w, service);
                }

                if (input.Portals?.Links.GetValueOrDefault(d.Id) is { } portal && reading.States[place] != DatasetState.NotApplicable)
                {
                    w.WriteStartObject("portal");
                    w.WriteString("name", portal.Portal.Name);
                    w.WriteString("url", portal.Address(m.IstatCode));
                    w.WriteString("holds", Portals.Holds(portal));
                    w.WriteString("source", portal.Source);
                    Text(w, "license", portal.Portal.License);
                    w.WriteEndObject();
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>How the reading of the municipality ended, when we last tried, what went wrong and who must act.</summary>
    private static void Outcome(Utf8JsonWriter w, Reading reading)
    {
        w.WriteStartObject("reading");
        w.WriteString("result", Reading.Key(reading.Group));
        Text(w, "last_attempt", reading.At?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        w.WriteStartArray("reasons");
        foreach (var reason in reading.Reasons)
        {
            w.WriteStartObject();
            w.WriteString("reason", reason.Key);
            w.WriteString("remedy", EnumText.ToSnake(reason.Remedy));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>The page of the municipality's site with these, and how many it lists.</summary>
    private static void Service(Utf8JsonWriter w, ServicePage page)
    {
        w.WriteStartObject("service_page");
        Text(w, "outcome", page.Outcome);
        Text(w, "url", page.Url);
        if (page.Items is { } items)
        {
            w.WriteNumber("items", items);
            w.WriteBoolean("is_total", page.IsTotal);
        }

        if (page.Year is { } year)
        {
            w.WriteNumber("year", year);
        }

        if (page.Dataset == WasteCalendars.Dataset && ServiceLists.Places(page).ToList() is { Count: > 0 } links)
        {
            w.WriteStartArray("links");
            foreach (var link in links)
            {
                w.WriteStartObject();
                w.WriteString("kind", link.Kind);
                w.WriteString("url", link.Url);
                Text(w, "place", link.Place?.Kind);
                Text(w, "text", link.Place?.Text);
                Sources.WriteNotice(w, link);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        Text(w, "read", page.ReadAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Text(w, "problem", page.Problem);
        w.WriteEndObject();
    }

    /// <summary>How many the national lists have here, by kind, and where the lists are.</summary>
    private static void National(Utf8JsonWriter w, List<NationalLists.Source> lists, MunicipalityScore m)
    {
        w.WriteStartArray("national");
        foreach (var source in lists)
        {
            var (list, counts) = source;
            w.WriteStartObject();
            w.WriteString("title", NationalLists.TitleOf(source));
            w.WriteString("publisher", list.Publisher);
            Text(w, "date", (counts[0].Edition ?? list.DataDate)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Text(w, "municipality_page", NationalLists.OwnPage(source, m));
            w.WriteString("page", list.LandingPage);
            w.WriteString("url", NationalLists.FileOf(source));
            Text(w, "license", list.License);
            w.WriteStartObject("counts");
            foreach (var count in counts.Where(c => !WasteCalendars.SectionKinds.Contains(c.Kind)))
            {
                w.WriteNumber(count.Kind, count.Count);
            }

            w.WriteEndObject();
            if (NationalLists.OwnPage(source, m) is { } own && NationalLists.Sections(source, own).ToList() is { Count: > 0 } sections)
            {
                w.WriteStartArray("links");
                foreach (var link in sections)
                {
                    w.WriteStartObject();
                    w.WriteString("kind", link.Kind);
                    w.WriteString("url", link.Url);
                    Text(w, "place", link.Place?.Kind);
                    Text(w, "text", link.Place?.Text);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>What the program found in the section of the site.</summary>
    /// <param name="withFiles">Whether to list the files: not when the record lists them.</param>
    private static void Search(Utf8JsonWriter w, DatasetDiscovery d, bool withFiles)
    {
        w.WriteStartObject("search");
        w.WriteString("outcome", d.Outcome);
        Text(w, "section", d.SectionUrls.FirstOrDefault());
        if (d.Editions.Count > 0)
        {
            w.WriteStartArray("editions");
            foreach (var e in d.Editions)
            {
                w.WriteStartObject();
                w.WriteString("period", e.Period);
                if (e.WholeYear)
                {
                    w.WriteBoolean("whole_year", true);
                }

                if (e.FilesNotLoaded > 0)
                {
                    w.WriteNumber("publications_not_loaded", e.FilesNotLoaded);
                }

                if (e.Withheld)
                {
                    w.WriteBoolean("withheld", true);
                    w.WriteNumber("publications", e.ItemCount);
                }
                else
                {
                    var documents = e.Items.SelectMany(i => i.Documents).ToList();
                    w.WriteNumber("files", documents.Count);
                    Strings(w, "titles", e.Items.Select(i => i.Title).Distinct().Take(3));
                    if (withFiles && documents.Count > 0)
                    {
                        w.WriteStartArray("links");
                        foreach (var document in documents.Take(3))
                        {
                            w.WriteStartObject();
                            w.WriteString("url", document.Url);
                            Text(w, "declared_format", document.Format);
                            w.WriteEndObject();
                        }

                        w.WriteEndArray();
                    }
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (d.WithoutPeriodWithheld > 0)
        {
            w.WriteNumber("without_period_withheld", d.WithoutPeriodWithheld);
        }

        if (d.WithoutPeriod.Count > 0)
        {
            w.WriteNumber("without_period", d.WithoutPeriod.Count);
            Strings(w, "without_period_titles", d.WithoutPeriod.Take(3));
        }

        Text(w, "note", d.Note);
        w.WriteEndObject();
    }

    private static void Record(Utf8JsonWriter w, DatasetRecord record, StateFile state)
    {
        if (record.LandingPage is not null)
        {
            w.WriteStartObject("page");
            Link(w, record.LandingPage, null, state);
            w.WriteEndObject();
        }

        Text(w, "license", record.License);
        w.WriteStartArray("editions");
        foreach (var edition in record.Editions)
        {
            w.WriteStartObject();
            w.WriteString("period", edition.Period.ToString());
            if (edition.Status != DatasetStatus.Published)
            {
                w.WriteString("status", EnumText.ToSnake(edition.Status));
            }

            w.WriteStartArray("files");
            foreach (var file in edition.Distributions)
            {
                w.WriteStartObject();
                Link(w, file.Url, file.DeclaredFormat, state);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
        if (record.OtherSources.Count > 0)
        {
            w.WriteStartArray("other_sources");
            foreach (var other in record.OtherSources)
            {
                w.WriteStartObject();
                w.WriteString("publisher", other.Publisher);
                Link(w, other.Url, other.DeclaredFormat, state);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (record.Curation is { } curation)
        {
            Text(w, "verified_by", curation.VerifiedBy);
            Text(w, "verified_on", curation.VerifiedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Text(w, "notes", curation.Notes);
        }
    }

    /// <summary>An address and its last check; without "outcome" nobody has checked it yet.</summary>
    private static void Link(Utf8JsonWriter w, string url, string? declaredFormat, StateFile state)
    {
        w.WriteString("url", url);
        Text(w, "declared_format", declaredFormat);
        if (!state.Urls.TryGetValue(url, out var s))
        {
            return;
        }

        w.WriteString("outcome", s.Outcome);
        w.WriteString("checked", s.LastCheckedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (Enum.TryParse<Outcome>(s.Outcome.Replace("_", "", StringComparison.Ordinal), true, out var outcome) && outcome.IsWorking())
        {
            Text(w, "format", s.DetectedFormat);
            if (s.Bytes is { } bytes)
            {
                w.WriteNumber("bytes", bytes);
            }

            return;
        }

        if (s.HttpStatus is { } status)
        {
            w.WriteNumber("http_status", status);
        }

        Text(w, "failing_since", s.FailingSince?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Text(w, "problem", s.Problem);
    }

    private static void Text(Utf8JsonWriter w, string name, string? value)
    {
        if (value is not null)
        {
            w.WriteString(name, value);
        }
    }

    private static void Strings(Utf8JsonWriter w, string name, IEnumerable<string> values)
    {
        w.WriteStartArray(name);
        foreach (var value in values)
        {
            w.WriteStringValue(value);
        }

        w.WriteEndArray();
    }

    // ---- On the page ----

    /// <summary>The place of the datasets on the page: the script fills it from the file.</summary>
    /// <param name="scriptVersion">Changes with the script, so that a browser does not use an older one.</param>
    public static void Section(StringBuilder b, string istatCode, string scriptVersion)
    {
        var file = $"../{File(istatCode)}";
        b.Append($"<section class=\"card\"><h2>{L.T("Datasets", "Dati")}</h2><p class=\"note\">{L.T("Open a dataset to see its editions, the files and the result of the last check of each link.", "Apri un dato per vederne le edizioni, i file e l'esito dell'ultimo controllo di ogni link.")}</p>");
        b.Append($"<div id=\"detail\" data-file=\"{file}\"><noscript><p class=\"empty\">{L.T("This list needs JavaScript. The names above lead to the latest file of each dataset all the same.", "Questo elenco ha bisogno di JavaScript. I nomi qui sopra portano comunque all'ultimo file di ogni dato.")}</p></noscript></div>");
        b.Append($"<p class=\"note\"><a href=\"{file}\" download>{L.T("All of this in one file", "Tutto questo in un file")}</a> (JSON, gzip)</p></section><script defer src=\"../{ScriptFile}?v={scriptVersion}\"></script>");
    }

    public static string Version(string script) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(script)))[..8];

    public static string Script(IReadOnlyList<DatasetScore> datasets)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Options))
        {
            w.WriteStartObject();
            w.WriteString("locale", L.Code);
            w.WriteString("program", DiscoveryApplier.MachineCurator);
            Map(w, "titles", datasets.Select(d => (d.Id, SitePages.Title(d))));
            Map(w, "others", datasets.Where(d => !L.It && d.TitleIt is not null).Select(d => (d.Id, d.TitleIt!))); // what the law calls it, for who reads in English
            Map(w, "status", Words(["published", "missing", "to_verify", "not_applicable", Scorer.Unreadable], L.Status));
            Map(w, "frequency", Words(datasets.Select(d => d.Frequency).Distinct(), L.Frequency));
            Map(w, "priority", Words(["high", "medium", "low"], p => L.T($"{L.Priority(p)} priority", $"priorità {L.Priority(p)}")));
            Map(w, "holder", Words(["municipality", "other"], L.Holder));
            Map(w, "live", Words(["vehicle_positions", "trip_updates", "service_alerts"], LiveBuses.Name));
            Map(w, "search", Words(Enum.GetValues<DiscoveryOutcome>().Select(EnumText.ToSnake), SitePages.DiscoveryOutcomeLabel));
            Map(w, "outcome", Words(Enum.GetValues<Outcome>().Select(EnumText.ToSnake), L.Outcome));
            Map(w, "words",
            [
                ("review", L.T("to review", "da rivedere")),
                ("score", L.T("score", "punteggio")),
                ("held", L.T("held by", "chi lo tiene")),
                ("latest", L.T("latest edition available", "ultima edizione disponibile")),
                ("expected", L.T("expected", "attesa")),
                ("format", L.T("best format found", "miglior formato trovato")),
                ("found", L.T("What the program found", "Che cosa ha trovato il programma")),
                ("section", L.T("section", "sezione")),
                ("year", L.T("whole year", "anno intero")),
                ("publications", L.T("publications", "pubblicazioni")),
                ("withheld", L.T("titles left out: they can name people", "titoli omessi: possono nominare persone")),
                ("not_loaded", L.T("publications whose files were not loaded (request budget)", "pubblicazioni con i file non caricati (limite di richieste)")),
                ("no_period_count", L.T("publications without a period in the title", "pubblicazioni senza periodo nel titolo")),
                ("no_period", L.T("without a period in the title", "senza periodo nel titolo")),
                ("note", L.T("note", "nota")),
                ("no_record", L.T("No record yet.", "Ancora nessuna scheda.")),
                ("data", L.T("data", "dati")),
                ("page", L.T("Page", "Pagina")),
                ("license", L.T("License", "Licenza")),
                ("at_least", L.T("at least", "almeno")),
                ("s_found", L.T("The municipality's site has a page for this", "Il sito del comune ha una pagina apposita")),
                ("s_found_waste", L.T("The municipality's site links the calendar", "Il sito del comune porta al calendario")),
                ("s_no_link_waste", L.T("We looked for the calendar on the municipality's site and did not find it", "Abbiamo cercato il calendario sul sito del comune e non l'abbiamo trovato")),
                ("s_empty", L.T("The municipality's site has a page for this, now empty", "Il sito del comune ha una pagina apposita, ora vuota")),
                ("s_unclear", L.T("The municipality's site has a page for this: a program cannot read what it lists", "Il sito del comune ha una pagina apposita: un programma non riesce a leggere che cosa contiene")),
                ("s_no_link", L.T("The home page of the municipality's site has no link to a page for this", "La pagina iniziale del sito del comune non ha un collegamento a una pagina apposita")),
                ("no_answer", L.T("does not answer", "non risponde")),
                ("s_failed", L.T("At the last attempt the page of the municipality's site could not be read", "All'ultimo tentativo la pagina del sito del comune non era leggibile")),
                ("also", L.T("Also published by", "Pubblicato anche da")),
                ("proposed", L.T("proposed automatically by iod discover", "proposta in automatico da iod discover")),
                ("verified", L.T("verified by", "verificata da")),
                ("not_verified", L.T("not verified", "non verificata")),
                ("on", L.T("on", "il")),
                ("since", L.T("since", "dal")),
                ("working", L.T("Working at the last check", "Funzionante all'ultimo controllo")),
                ("not_checked", L.T("not checked yet", "non ancora controllato")),
                ("loading", L.T("Loading the datasets…", "Carico i dati…")),
                ("failed", L.T("The list could not be loaded: reload the page, or download the file below.", "Non è stato possibile caricare l'elenco: ricarica la pagina, o scarica il file qui sotto.")),
            ]);
            w.WriteEndObject();
        }

        return $"const T={Encoding.UTF8.GetString(stream.ToArray())};\n{Code}\n";
    }

    private static IEnumerable<(string, string)> Words(IEnumerable<string> keys, Func<string, string> label) => keys.Select(k => (k, label(k)));

    private static void Map(Utf8JsonWriter w, string name, IEnumerable<(string Key, string Value)> items)
    {
        w.WriteStartObject(name);
        foreach (var (key, value) in items)
        {
            w.WriteString(key, value);
        }

        w.WriteEndObject();
    }

    // Text always goes in as text, never as HTML: titles and addresses come from the sites of the municipalities.
    private const string Code = """
        (()=>{const W=T.words,box=document.getElementById('detail');if(!box)return;
        const el=(tag,css,...children)=>{const e=document.createElement(tag);if(css)e.className=css;e.append(...children.filter(c=>c!==null&&c!==undefined&&c!==''));return e};
        const web=u=>/^https?:\/\//i.test(u),link=(url,text,css)=>{if(!web(url))return el('span',css,text);const a=el('a',css,text);a.href=url;return a};
        const short=u=>u.length<=80?u:u.slice(0,77)+'…',small=(...c)=>el('small','sub',...c),word=(map,key)=>map[key]??String(key).replaceAll('_',' ');
        const badge=s=>el('span','badge st-'+s,word(T.status,s)),number=(n,d)=>n.toLocaleString(T.locale,{minimumFractionDigits:d,maximumFractionDigits:d});
        const size=n=>n<1024?n+' B':n<1048576?number(n/1024,0)+' KB':number(n/1048576,1)+' MB';
        // Escapes that are not UTF-8 are Latin-1 ("%E0" is "à"); some names are escaped twice.
        const file=u=>{let p=u.split(/[?#]/)[0].replace(/\/+$/,'').split('/').pop();try{p=decodeURIComponent(p)}catch{}return p.replace(/%([0-9a-f]{2})/gi,(_,x)=>String.fromCharCode(parseInt(x,16)))||u};
        const check=(f,quiet)=>{if(!f.outcome)return quiet?null:small(' '+W.not_checked);
        const works=f.outcome==='ok'||f.outcome==='not_modified',e=works?el('small','ok',' ✓ '+[f.format,f.bytes===undefined?null:size(f.bytes)].filter(Boolean).join(', ')):el('small','bad',' ✗ '+(f.http_status??word(T.outcome,f.outcome))+(f.failing_since?' '+W.since+' '+f.failing_since:''));
        e.dataset.tip=works?W.working+' ('+f.checked+')':f.problem??word(T.outcome,f.outcome);return e};
        const list=items=>el('ul','',...items.map(i=>el('li','',...i)));
        const search=(s)=>{const out=[el('p','',el('b','',W.found),s.section?' · ':'',s.section?link(s.section,W.section):'',' ',small(word(T.search,s.outcome)))],lines=[];
        for(const e of s.editions??[]){const lost=e.publications_not_loaded?'; '+e.publications_not_loaded+' '+W.not_loaded:'',period=el('b','',e.period+(e.whole_year?' ('+W.year+')':''));
        if(e.withheld)lines.push([period,': '+e.publications+' '+W.publications+' ',small('('+W.withheld+')'),lost]);
        else{const links=(e.links??[]).flatMap((l,i)=>[i?', ':' (',link(l.url,l.declared_format??'file','mono')]);if(links.length)links.push(e.files>3?', …)':')');
        lines.push([period,': '+e.titles.join(' · ')+' — '+e.files+' file',...links,lost])}}
        if(s.without_period_withheld)lines.push([s.without_period_withheld+' '+W.no_period_count]);
        if(s.without_period)lines.push([W.no_period+': '+s.without_period_titles.join(' · ')+(s.without_period>3?' …':'')]);
        if(s.note)lines.push([W.note+': '+s.note]);if(lines.length)out.push(list(lines));return out};
        const record=d=>{const out=[];if(d.page)out.push(el('p','',W.page+': ',link(d.page.url,short(d.page.url)),check(d.page,true)));
        if(d.license)out.push(el('p','',W.license+': '+d.license));
        for(const e of d.editions)out.push(el('p','',el('b','',e.period),e.status?' ':'',e.status?badge(e.status):''),list(e.files.map(f=>[link(f.url,file(f.url),'mono'),f.declared_format?small(' '+f.declared_format):'',check(f)])));
        for(const o of d.other_sources??[])out.push(el('p','',W.also+' '+o.publisher+': ',link(o.url,short(o.url)),check(o)));
        out.push(el('p','note',(d.verified_by===T.program?W.proposed:d.verified_by?W.verified+' '+d.verified_by:W.not_verified)+(d.verified_on?' '+W.on+' '+d.verified_on:'')));
        if(d.notes)out.push(el('p','note',d.notes));return out};
        const body=d=>{const facts=[[W.latest,d.latest],[W.expected,d.expected],[W.format,d.best_format]].filter(f=>f[1]).flatMap((f,i)=>[(i?' · ':'')+f[0]+': ',i?f[1]:el('b','',f[1])]);
        const b=el('div','body',el('p','note',[T.others[d.id],word(T.frequency,d.frequency),word(T.priority,d.priority),W.held+': '+word(T.holder,d.holder)].filter(Boolean).join(' · ')));
        if(facts.length)b.append(el('p','',...facts));if(d.search)b.append(...search(d.search));if(d.editions)b.append(...record(d));for(const n of d.national??[])b.append(el('p','',n.title,...('vote'in n.counts||'own'in n.counts||'group'in n.counts||'former'in n.counts||'traffic_cameras'in n.counts||'waste_page'in n.counts?(n.date=n.date?.replace(/-12-31$/,''),[]):[': ',el('b','',number(Object.values(n.counts).reduce((x,y)=>x+y,0),0))]),' · ',link('vote'in n.counts?n.url:n.municipality_page??n.page,n.publisher),n.date?small(' '+n.date):''));for(const r of d.realtime??[])b.append(el('p','',link(r.url,word(T.live,r.kind)),' · ',r.page?link(r.page,r.publisher):r.publisher,small(' '+(r.answered?r.format:W.no_answer)+' '+r.checked.slice(0,10))));const s=d.service_page;if(s){const k='s_'+s.outcome,t=s.outcome?d.id==='B03'&&W[k+'_waste']||W[k]:W.s_failed;b.append(el('p','',s.url?link(s.url,t):t,s.year?' '+s.year:'',s.outcome==='found'&&s.items!==undefined&&d.id!=='B03'?el('b','',': '+(s.is_total?'':W.at_least+' ')+number(s.items,0)):'',s.read?small(' '+s.read):'',...(s.links??[]).flatMap(l=>[' · ',link(l.url,l.text),l.year?' '+l.year:''])));if(s.outcome&&s.problem)b.append(el('p','note',W.s_failed))}const q=d.portal;if(q)b.append(el('p','',el('span','e',q.name),': ',link(q.url,q.holds),small(' '+W.data+': '+q.source)));if(!d.search&&!d.editions&&!d.national&&!d.realtime&&!s&&!q)b.append(el('p','empty',W.no_record));return b};
        // A dataset is drawn when it is opened: a municipality can have hundreds of files.
        const row=d=>{const e=el('details','',el('summary','',el('b','',d.id),' '+(T.titles[d.id]??'')+' ',badge(d.status),d.verified_by===T.program?el('span','badge st-machine',W.review):'',d.score===undefined?'':small(' '+W.score+' '+number(d.score,1))));
        e.id=d.id;e.addEventListener('toggle',()=>{if(e.open&&!e.querySelector('.body'))e.append(body(d))});return e};
        const open=()=>{const e=document.getElementById(location.hash.slice(1));if(e?.tagName==='DETAILS'){e.open=true;e.scrollIntoView()}};
        box.replaceChildren(el('p','empty',W.loading));
        iod.load(box.dataset.file).then(m=>{box.replaceChildren(...m.datasets.map(row));open();addEventListener('hashchange',open)}).catch(()=>box.replaceChildren(el('p','empty',W.failed)))})();
        """;
}
