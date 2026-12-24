using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ItalianOpenData.Site;

/// <summary>
/// The list of all the municipalities: for each, the icons of the data it has, how the reading ended and why. The rows
/// are written by a script from compact data inside the page: with 7,893 municipalities, rows in HTML would weigh several
/// megabytes. The filters are in the address, so other pages can link to a list already filtered.
/// </summary>
public static class MunicipalitiesPage
{
    /// <summary>The address of the list with some filters on: names of the form's fields and their values, null for none.</summary>
    /// <param name="prefix">The way back to the root of the language: "" or "../".</param>
    public static string Link(string prefix, params (string Field, string? Value)[] filters) =>
        $"{prefix}municipalities/index.html#{string.Join('&', filters.Where(f => f.Value is not null).Select(f => $"{f.Field}={Uri.EscapeDataString(f.Value!)}"))}";

    public static string Page(SitePages.Inputs input)
    {
        var readings = input.Scores.Municipalities.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.IstatCode, StringComparer.Ordinal).Select(m => input.Readings[m.IstatCode]).ToList();
        var datasets = readings.FirstOrDefault()?.Score.Datasets ?? [];
        var ids = datasets.Select(d => d.Id).ToList();
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Municipalities — Italian Open Data", "Comuni — Italian Open Data"), L.T("Every Italian municipality: which data it has, what we could read and why not the rest.", "Tutti i comuni italiani: quali dati hanno, che cosa siamo riusciti a leggere e perché non il resto."), "../", "municipalities/index.html");
        DatasetIcons.Sprite(b, ids);
        b.Append($"<h1>{L.T("Municipalities", "Comuni")}</h1>");
        b.Append($"<p class=\"sub\">{L.T("Which data each municipality has, what we could read, and why not the rest. Click an icon to open the data, a name for the details.", "Quali dati ha ogni comune, che cosa siamo riusciti a leggere e perché non il resto. Un clic su un'icona apre il dato, sul nome i dettagli.")}</p>");

        b.Append("<section class=\"card\"><form class=\"filters\" id=\"filters\" hidden>");
        b.Append($"<label class=\"wide\">{L.T("Search", "Cerca")}<input type=\"search\" name=\"q\" placeholder=\"{L.T("Name, province or ISTAT code", "Nome, provincia o codice ISTAT")}\"></label>");
        Select(b, "region", L.T("Region", "Regione"), readings.Select(r => r.Score.Region).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(r => (r, r)));
        Select(b, "province", L.T("Province", "Provincia"), readings.Select(r => r.Score.Province).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p => (p, p)));
        Select(b, "group", L.T("Outcome", "Esito"), Enum.GetValues<ReadingGroup>().Select(g => (Reading.Key(g), Reading.Label(g))));
        Select(b, "has", L.T("With the dataset", "Con il dato"), datasets.Where(d => d.Holder == "municipality").Select(d => (d.Id, DatasetIcons.Short(d.Id, SitePages.Title(d)))));
        var reasons = readings.SelectMany(r => r.Reasons).DistinctBy(r => (r.Key, r.Remedy)).OrderBy(r => r.Label, StringComparer.Ordinal).ToList();
        Select(b, "why", L.T("Reason", "Motivo"), reasons.DistinctBy(r => r.Key).Select(r => (r.Key, r.Label)));
        Select(b, "size", L.T("Size", "Dimensione"), new[] { "small", "medium", "large" }.Select(s => (s, L.Size(s))));
        b.Append($"<label>{L.T("Order", "Ordine")}<select name=\"sort\"><option value=\"\">{L.T("by name", "per nome")}</option><option value=\"found\">{L.T("most data first", "prima chi ha più dati")}</option>{(ScoreDisplay.Shown ? $"<option value=\"score\">{L.T("highest score first", "prima il punteggio più alto")}</option>" : "")}</select></label>");
        b.Append("</form>");

        Legend(b);
        b.Append("<p class=\"count\" id=\"count\" aria-live=\"polite\"></p>");
        b.Append($"<table class=\"list\" id=\"list\"><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Data available", "Dati disponibili")}</th><th>{L.T("Outcome and reason", "Esito e motivo")}</th><th class=\"num\">{L.T("Files that open", "File che si aprono")}</th>{(ScoreDisplay.Shown ? $"<th class=\"num\">{L.T("Score", "Punteggio")}</th>" : "")}</tr></thead><tbody></tbody></table>");
        b.Append($"<p><button type=\"button\" id=\"more\" hidden>{L.T("Show more", "Mostra altri")}</button></p>");
        b.Append($"<noscript><p class=\"empty\">{L.T("This list needs JavaScript. The same data are in the database", "Questo elenco ha bisogno di JavaScript. Gli stessi dati sono nel database")}: {SiteGenerator.DatabaseLink(input.RepositoryUrl)}.</p></noscript>");
        b.Append("<p class=\"note\">");
        if (ScoreDisplay.Shown)
        {
            b.Append(L.T(
                "<b>Score</b>: 0–100, over the 12 mandatory datasets, shown only for the municipalities in the <a href=\"../rankings.html\">rankings</a>. ",
                "<b>Punteggio</b>: da 0 a 100, sui 12 dati obbligatori, solo per i comuni in <a href=\"../rankings.html\">classifica</a>. "));
        }

        b.Append(BusTimetables.WhereServicesComeFrom(input)).Append("</p></section>");

        b.Append("<script type=\"application/json\" id=\"data\">").Append(Data(readings, datasets, reasons)).Append("</script>");
        b.Append("<script>\n").Append(Script).Append("\n</script>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void Legend(StringBuilder b)
    {
        b.Append("<div class=\"legend\">");
        foreach (var (css, id, label) in new[]
        {
            ("o", "A01", L.T("available", "disponibile")),
            ("w", "A01", L.T("found, to check or expired", "trovato, da controllare o scaduto")),
            ("x", "A01", L.T("found, files do not open", "trovato, file non apribili")),
            ("n", "A01", L.T("missing or not known", "manca o non si sa")),
        })
        {
            b.Append($"<span><span class=\"ic {css}\">{DatasetIcons.Use(id)}</span> {E(label)}</span>");
        }

        b.Append("</div>");
    }

    private static void Select(StringBuilder b, string name, string label, IEnumerable<(string Value, string Label)> options)
    {
        b.Append($"<label>{E(label)}<select name=\"{name}\"><option value=\"\">{L.T("all", "tutti")}</option>");
        foreach (var (value, text) in options)
        {
            b.Append($"<option value=\"{E(value)}\">{E(text)}</option>");
        }

        b.Append("</select></label>");
    }

    /// <summary>The rows as arrays, in the order the script reads them; the words once, in tables.</summary>
    private static string Data(List<Reading> readings, IReadOnlyList<Scoring.DatasetScore> datasets, List<ReadingReason> reasons)
    {
        var places = readings.Select(r => (r.Score.Region, r.Score.Province)).Distinct().ToList();
        var placeIndex = places.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
        var reasonIndex = reasons.Select((r, i) => (Key: (r.Key, r.Remedy), i)).ToDictionary(x => x.Key, x => x.i);
        string[] sizes = ["small", "medium", "large"];
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream)) // its default encoder escapes "<", so the data cannot close the script
        {
            w.WriteStartObject();
            Rows(w, "places", places, p => [p.Region, p.Province]);
            Rows(w, "groups", Enum.GetValues<ReadingGroup>(), g => [Reading.Key(g), Reading.One(g), Reading.IsRead(g) ? "1" : ""]);
            Rows(w, "sizes", sizes, s => [s, L.Size(s)]);
            Rows(w, "reasons", reasons, r => [r.Key, r.Label, Reading.Who(r.Remedy)]);
            Rows(w, "datasets", datasets, d => [d.Id, DatasetIcons.Short(d.Id, SitePages.Title(d)), SitePages.Title(d), d.Category]);
            Rows(w, "states", Enum.GetValues<DatasetState>(), s => [((char)s).ToString(), Reading.Label(s)]);
            w.WriteBoolean("scores", ScoreDisplay.Shown);
            w.WriteStartObject("words");
            w.WriteString("of", L.T("of", "su"));
            w.WriteString("one", L.T("municipality", "comune"));
            w.WriteString("many", L.T("municipalities", "comuni"));
            w.WriteString("none", L.T("No municipality matches these filters.", "Nessun comune corrisponde a questi filtri."));
            w.WriteString("mandatory", L.T("mandatory datasets found", "dati obbligatori trovati"));
            w.WriteString("tried", L.T("last try", "ultimo tentativo"));
            w.WriteString("who", L.T("who must act", "chi deve agire"));
            w.WriteString("opens", L.T("opens", "apre"));
            w.WriteString("page", L.T("web page", "pagina web"));
            w.WriteString("section", L.T("opens its page on the site", "apre la sua pagina sul sito"));
            w.WriteString("links", $"{L.Shared("../")}data/{DirectLink.FileName}");
            w.WriteString("locale", L.Code);
            w.WriteEndObject();

            w.WriteStartArray("rows");
            foreach (var r in readings)
            {
                w.WriteStartArray();
                w.WriteStringValue(r.Score.IstatCode);
                w.WriteStringValue(r.Score.Name);
                w.WriteNumberValue(placeIndex[(r.Score.Region, r.Score.Province)]);
                w.WriteNumberValue(Array.IndexOf(sizes, r.Score.SizeClass));
                w.WriteNumberValue((int)r.Group);
                w.WriteStringValue(string.Concat(r.States.Select(s => (char)s)));
                w.WriteNumberValue(r.Found);
                w.WriteNumberValue(r.Expected);
                w.WriteNumberValue(r.Score.LinksWorking);
                w.WriteNumberValue(r.Score.LinksTotal);
                w.WriteStartArray();
                foreach (var reason in r.Reasons)
                {
                    w.WriteNumberValue(reasonIndex[(reason.Key, reason.Remedy)]);
                }

                w.WriteEndArray();
                w.WriteStringValue(r.At?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "");
                if (ScoreDisplay.Shown && r.InRankings)
                {
                    w.WriteNumberValue(r.CategoryScore!.Value);
                }
                else
                {
                    w.WriteNullValue();
                }

                // The best format of the local services, by position of the dataset: what makes a tag say "GTFS".
                w.WriteStartObject();
                for (var i = 0; i < r.Score.Datasets.Count; i++)
                {
                    var d = r.Score.Datasets[i];
                    if (d.Category != "A" && r.States[i] == DatasetState.Available && DirectLink.Known(r.BestFormat(d)) is { } format)
                    {
                        w.WriteString(i.ToString(CultureInfo.InvariantCulture), Reading.Format(format));
                    }
                    else if (r.States[i] == DatasetState.Expired)
                    {
                        w.WriteString(i.ToString(CultureInfo.InvariantCulture), L.T("expired", "scaduto"));
                    }
                }

                w.WriteEndObject();
                w.WriteEndArray();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Rows<T>(Utf8JsonWriter w, string name, IEnumerable<T> items, Func<T, string[]> cells)
    {
        w.WriteStartArray(name);
        foreach (var item in items)
        {
            w.WriteStartArray();
            foreach (var cell in cells(item))
            {
                w.WriteStringValue(cell);
            }

            w.WriteEndArray();
        }

        w.WriteEndArray();
    }

    private const string Script = """
        (()=>{const D=JSON.parse(document.getElementById('data').textContent),W=D.words,STEP=100;
        const form=document.getElementById('filters'),body=document.querySelector('#list tbody'),more=document.getElementById('more'),count=document.getElementById('count');
        const plain=s=>s.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase();
        const states=Object.fromEntries(D.states),number=new Intl.NumberFormat(W.locale,{useGrouping:'always'}),score=new Intl.NumberFormat(W.locale,{minimumFractionDigits:1,maximumFractionDigits:1});
        const rows=D.rows.map(r=>({istat:r[0],name:r[1],place:D.places[r[2]],size:D.sizes[r[3]]||['',''],group:D.groups[r[4]],states:r[5],found:r[6],expected:r[7],working:r[8],links:r[9],why:r[10].map(i=>D.reasons[i]),at:r[11],score:r[12],formats:r[13],read:D.groups[r[4]][2]==='1'}));
        for(const r of rows)r.text=plain(r.name+' '+r.place[1]+' '+r.istat);
        const el=(tag,css,text)=>{const e=document.createElement(tag);if(css)e.className=css;if(text!==undefined)e.textContent=text;return e};
        const SVG='http://www.w3.org/2000/svg';
        const icon=id=>{const s=document.createElementNS(SVG,'svg'),u=document.createElementNS(SVG,'use');s.setAttribute('class','i');s.setAttribute('aria-hidden','true');u.setAttribute('href','#i-'+id);s.append(u);return s};
        const look=s=>'owx'.includes(s)?s:'pe'.includes(s)?'w':'n';
        const cell=(css,...children)=>{const td=el('td',css);td.append(...children);return td};
        // An icon leads to the page of the municipality until the addresses arrive, then straight to the data.
        let links=null;const waiting=new Set();
        const point=(a,istat,id,tip)=>{const l=links[istat]?.[id];if(!l)return;a.href=l[0];a.target='_blank';a.rel='noopener noreferrer';
        a.dataset.tip=tip+' · '+(l[1]?W.opens+': '+(l[2]==='HTML'?W.page:l[2]||'file')+(l[1]==='current'?'':', '+l[1]):W.section);a.setAttribute('aria-label',a.dataset.tip)};
        const aim=(a,istat,id,tip)=>{a.href=istat+'.html#'+id;if(links)point(a,istat,id,tip);else waiting.add([a,istat,id,tip])};
        const line=r=>{const tr=el('tr'),a=el('a','',r.name);a.href=r.istat+'.html';
        const strip=el('div','strip'),tags=el('div','tags');
        D.datasets.forEach((d,i)=>{const s=r.states[i],tip=d[2]+': '+states[s];
        const mark=css=>{const known='owxe'.includes(s),e=el(known?'a':'span',css);e.dataset.tip=tip;if(known){e.setAttribute('aria-label',tip);aim(e,r.istat,d[0],tip)}return e};
        if(d[3]==='A'){const c=mark('ic '+look(s));c.append(icon(d[0]));strip.append(c)}
        else if('owxe'.includes(s)){const t=mark('tag '+look(s));t.append(icon(d[0]),d[1]+(r.formats[i]?' · '+r.formats[i]:''));tags.append(t)}});
        const data=cell('data',strip);if(tags.children.length)data.append(tags);if(r.read)data.append(el('small','',r.found+' '+W.of+' '+r.expected+' '+W.mandatory));
        const badge=el('span','badge g-'+r.group[0],r.group[1]);if(r.at)badge.dataset.tip=W.tried+': '+r.at;
        const outcome=cell('outcome',badge);for(const w of r.why){const s=el('small','why',w[1]);s.dataset.tip=W.who+': '+w[2];outcome.append(s)}
        const files=cell('num files',!r.links||!r.working&&r.why.some(w=>w[0]==='unchecked')?'–':number.format(r.working)+' / '+number.format(r.links));
        const points=cell('num points',r.score===null?'–':score.format(r.score));
        tr.append(cell('name',a,el('small','',r.place[1]+' · '+r.size[1])),data,outcome,files);if(D.scores)tr.append(points);return tr};
        let found=[],shown=0;
        const show=()=>{body.append(...found.slice(shown,shown+STEP).map(line));shown=Math.min(shown+STEP,found.length);more.hidden=shown>=found.length};
        const sorts={found:(a,b)=>b.found-a.found||b.working-a.working,score:(a,b)=>(b.score??-1)-(a.score??-1)};
        const apply=()=>{const f=Object.fromEntries(new FormData(form)),q=plain(f.q.trim()),has=D.datasets.findIndex(d=>d[0]===f.has);
        found=rows.filter(r=>(!q||r.text.includes(q))&&(!f.region||r.place[0]===f.region)&&(!f.province||r.place[1]===f.province)&&(!f.group||r.group[0]===f.group)&&(!f.why||r.why.some(w=>w[0]===f.why))&&(!f.size||r.size[0]===f.size)&&(has<0||r.states[has]==='o'));
        if(sorts[f.sort])found.sort(sorts[f.sort]);
        body.replaceChildren();shown=0;show();count.textContent=found.length?number.format(found.length)+' '+(found.length===1?W.one:W.many):W.none;
        const p=new URLSearchParams(Object.entries(f).filter(([,v])=>v));history.replaceState(null,'',p.size?'#'+p:location.pathname+location.search)};
        const read=()=>{const p=new URLSearchParams(location.hash.slice(1));for(const e of form.elements)if(e.name)e.value=p.get(e.name)??'';for(const e of form.elements)if(e.tagName==='SELECT'&&e.selectedIndex<0)e.value='';apply()};
        form.hidden=false;form.addEventListener('submit',e=>e.preventDefault());form.addEventListener('input',apply);more.addEventListener('click',show);addEventListener('hashchange',read);read();
        fetch(W.links).then(x=>x.ok?x.json():{}).then(x=>{links=x;for(const w of waiting)point(...w);waiting.clear()}).catch(()=>{})})();
        """;

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
