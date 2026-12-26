using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ItalianOpenData.Site;

/// <summary>
/// The list of all the municipalities: for each, a tile per theme with how many of its data open, how the reading ended and why. The rows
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
        var themes = Themes.Of(input.Repository?.Catalog, datasets);
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Municipalities — Italian Open Data", "Comuni — Italian Open Data"), L.T("Every Italian municipality: which data it has, what we could read and why not the rest.", "Tutti i comuni italiani: quali dati hanno, che cosa siamo riusciti a leggere e perché non il resto."), "../", "municipalities/index.html");
        b.Append($"<h1>{L.T("Municipalities", "Comuni")}</h1>");
        b.Append($"<p class=\"sub\">{L.T("Which data each municipality has, what we could read, and why not the rest. Click a theme to see its data, a name for the details.", "Quali dati ha ogni comune, che cosa siamo riusciti a leggere e perché non il resto. Un clic su un tema ne mostra i dati, sul nome i dettagli.")}</p>");

        b.Append("<section class=\"card\"><form class=\"filters\" id=\"filters\" hidden>");
        b.Append($"<label class=\"wide\">{L.T("Search", "Cerca")}<input type=\"search\" name=\"q\" placeholder=\"{L.T("Name, province or ISTAT code", "Nome, provincia o codice ISTAT")}\"></label>");
        Select(b, "region", L.T("Region", "Regione"), readings.Select(r => r.Score.Region).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(r => (r, r)));
        Select(b, "province", L.T("Province", "Provincia"), readings.Select(r => r.Score.Province).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p => (p, p)));
        Select(b, "group", L.T("Outcome", "Esito"), Enum.GetValues<ReadingGroup>().Select(g => (Reading.Key(g), Reading.Label(g))));
        b.Append($"<label>{L.T("With the dataset", "Con il dato")}<select name=\"has\"><option value=\"\">{L.T("all", "tutti")}</option>");
        foreach (var theme in themes)
        {
            b.Append($"<optgroup label=\"{E(theme.Name)}\">");
            Options(b, theme.Places.Where(p => input.Portals?.Links.ContainsKey(datasets[p].Id) != true || !readings.All(r => Portals.IsOnly(datasets[p], r.States[p]))).Select(p => (datasets[p].Id, DatasetNames.Short(datasets[p]))));
            b.Append("</optgroup>");
        }

        b.Append("</select></label>");
        var reasons = readings.SelectMany(r => r.Reasons).DistinctBy(r => (r.Key, r.Remedy)).OrderBy(r => r.Label, StringComparer.Ordinal).ToList();
        Select(b, "why", L.T("Reason", "Motivo"), reasons.DistinctBy(r => r.Key).Select(r => (r.Key, r.Label)));
        Select(b, "size", L.T("Size", "Dimensione"), new[] { "small", "medium", "large" }.Select(s => (s, L.Size(s))));
        b.Append($"<label>{L.T("Order", "Ordine")}<select name=\"sort\"><option value=\"\">{L.T("by name", "per nome")}</option><option value=\"found\">{L.T("most data first", "prima chi ha più dati")}</option>{(ScoreDisplay.Shown ? $"<option value=\"score\">{L.T("highest score first", "prima il punteggio più alto")}</option>" : "")}</select></label>");
        b.Append("</form>");

        Legend(b, themes, input.Portals is { Links.Count: > 0 } ? input.Portals : null);
        b.Append("<p class=\"count\" id=\"count\" aria-live=\"polite\"></p>");
        b.Append($"<table class=\"list\" id=\"list\"><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Data available", "Dati disponibili")}</th><th>{L.T("Outcome and reason", "Esito e motivo")}</th><th class=\"num\">{L.T("Files that open", "File che si aprono")}</th>{(ScoreDisplay.Shown ? $"<th class=\"num\">{L.T("Score", "Punteggio")}</th>" : "")}</tr></thead><tbody></tbody></table>");
        b.Append($"<p><button type=\"button\" id=\"more\" hidden>{L.T("Show more", "Mostra altri")}</button></p>");
        b.Append($"<noscript><p class=\"empty\">{L.T("This list needs JavaScript. The same data are in the database", "Questo elenco ha bisogno di JavaScript. Gli stessi dati sono nel database")}: {SiteGenerator.DatabaseLink(input.RepositoryUrl)}.</p></noscript>");
        b.Append("<p class=\"note\">");
        if (ScoreDisplay.Shown)
        {
            b.Append(L.T(
                "<b>Score</b>: 0–100, over the mandatory datasets, shown only for the municipalities in the <a href=\"../rankings.html\">rankings</a>. ",
                "<b>Punteggio</b>: da 0 a 100, sui dati obbligatori, solo per i comuni in <a href=\"../rankings.html\">classifica</a>. "));
        }

        b.Append(BusTimetables.WhereServicesComeFrom(input)).Append("</p></section>");

        b.Append("<script type=\"application/json\" id=\"data\">").Append(Data(readings, datasets, themes, reasons, input.Portals)).Append("</script>");
        b.Append("<script>\n").Append(Script).Append("\n</script>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void Legend(StringBuilder b, IReadOnlyList<Theme> themes, National.PortalCatalog? portals)
    {
        if (themes.Count == 0)
        {
            return;
        }

        b.Append("<div class=\"legend\">");
        Sample("full", "4/4", L.T("all open", "si aprono tutti"));
        Sample("part", "2/4", L.T("some open", "se ne apre qualcuno"));
        Sample("closed", "0/4", L.T("there, but their files do not open", "ci sono, ma i file non si aprono"));
        Sample("none", "0/4", L.T("looked for, not found", "cercati, non trovati"));
        Sample("none", "–", L.T("we do not know", "non lo sappiamo"));
        if (portals is not null)
        {
            Sample("else", "0/4", L.T($"{Portals.Name(portals)} has some more: +1 is how many", $"altri si consultano su {Portals.Name(portals)}: +1 dice quanti"), "+1");
        }

        if (themes.FirstOrDefault(t => t.Optional) is { } optional)
        {
            b.Append($"<span><span class=\"th tile part opt\">{Themes.Drawing(optional.Id)}<b>3</b></span>{L.T("optional: only how many there are", "facoltativi: solo quanti ce ne sono")}</span>");
        }

        b.Append("</div>");

        void Sample(string css, string count, string label, string? more = null) => b.Append($"<span><span class=\"th tile {css}\">{Themes.Drawing(themes[0].Id)}<b>{count}</b>{(more is null ? "" : $"<em>{more}</em>")}</span>{E(label)}</span>");
    }

    private static void Select(StringBuilder b, string name, string label, IEnumerable<(string Value, string Label)> options)
    {
        b.Append($"<label>{E(label)}<select name=\"{name}\"><option value=\"\">{L.T("all", "tutti")}</option>");
        Options(b, options);
        b.Append("</select></label>");
    }

    private static void Options(StringBuilder b, IEnumerable<(string Value, string Label)> options)
    {
        foreach (var (value, text) in options)
        {
            b.Append($"<option value=\"{E(value)}\">{E(text)}</option>");
        }
    }

    /// <summary>The rows as arrays, in the order the script reads them; the words once, in tables.</summary>
    private static string Data(List<Reading> readings, IReadOnlyList<Scoring.DatasetScore> datasets, IReadOnlyList<Theme> themes, List<ReadingReason> reasons, National.PortalCatalog? portals)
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
            Rows(w, "datasets", datasets, d => [d.Id, DatasetNames.Short(d)]);
            Rows(w, "themes", themes, t => [t.Id.Length == 0 ? "none" : t.Id, t.Name, t.About ?? "", t.Optional ? "1" : "", string.Join(',', t.Places), string.Join(',', t.Counted)]);
            Rows(w, "states", Enum.GetValues<DatasetState>(), s => [((char)s).ToString(), Reading.Label(s)]);
            var linked = datasets.Index().Select(x => (Place: x.Index, Link: portals?.Links.GetValueOrDefault(x.Item.Id))).Where(x => x.Link is not null).ToList();
            Rows(w, "portals", linked, x => [x.Place.ToString(CultureInfo.InvariantCulture), x.Link!.Portal.MunicipalityPage.Replace("{topic}", x.Link.Topic, StringComparison.Ordinal), Portals.Says(x.Link, DatasetState.Missing), Portals.Says(x.Link, DatasetState.Available), Portals.Source(x.Link), x.Link.Everywhere ? "1" : "", datasets[x.Place].Holder == "municipality" ? "" : "1"]);
            w.WriteBoolean("scores", ScoreDisplay.Shown);
            w.WriteStartObject("words");
            w.WriteString("of", L.T("of", "su"));
            w.WriteString("one", L.T("municipality", "comune"));
            w.WriteString("many", L.T("municipalities", "comuni"));
            w.WriteString("none", L.T("No municipality matches these filters.", "Nessun comune corrisponde a questi filtri."));
            w.WriteString("national", L.T("national list", "elenco nazionale"));
            w.WriteString("mandatory", L.T("mandatory datasets found", "dati obbligatori trovati"));
            w.WriteString("opens", L.T("with a file that opens", "con un file che si apre"));
            w.WriteString("tried", L.T("last try", "ultimo tentativo"));
            w.WriteString("who", L.T("who must act", "chi deve agire"));
            w.WriteString("page", Reading.Format("HTML"));
            w.WriteString("image", Reading.Format("IMAGE"));
            w.WriteString("open", L.T("open", "si aprono"));
            w.WriteString("unknown", L.T("not known", "non lo sappiamo"));
            w.WriteString("found", L.T("found", "trovati"));
            w.WriteString("waiting", L.T("still to look for", "ancora da cercare"));
            w.WriteString("elsewhere", portals is { Links.Count: > 0 } ? Portals.Name(portals) : "");
            w.WriteString("more", L.T("more on", "su"));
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
                w.WriteNumberValue(r.Total);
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

                w.WriteNumberValue(r.Waiting);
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
        const rows=D.rows.map(r=>({istat:r[0],name:r[1],place:D.places[r[2]],size:D.sizes[r[3]]||['',''],group:D.groups[r[4]],states:r[5],found:r[6],expected:r[7],working:r[8],links:r[9],why:r[10].map(i=>D.reasons[i]),at:r[11],score:r[12],waiting:r[13],read:D.groups[r[4]][2]==='1'}));
        for(const r of rows)r.text=plain(r.name+' '+r.place[1]+' '+r.istat);
        const el=(tag,css,text)=>{const e=document.createElement(tag);if(css)e.className=css;if(text!==undefined)e.textContent=text;return e};
        const cell=(css,...children)=>{const td=el('td',css);td.append(...children);return td};
        const themes=D.themes.map(t=>({id:t[0],name:t[1],about:t[2],optional:t[3]==='1',places:t[4].split(',').map(Number),counted:t[5].split(',').map(Number)}));
        const portals=new Map((D.portals??[]).map(p=>[+p[0],{url:p[1],says:p[2],also:p[3],source:p[4],everywhere:p[5]==='1',only:p[6]==='1'}]));
        // The same count as Themes.Count: "n" is looked for and not found, "/" does not apply, "0" has none in the national list, "-" was not looked for yet (in the total of a mandatory theme), "v" and "z" may have nothing to publish, "b" is in no timetable collected.
        const tally=(r,t)=>{const s=t.counted.map(p=>r.states[p]).filter(c=>!'/-0vzb'.includes(c)),open=s.filter(c=>c==='o').length,found=s.filter(c=>'owxpe'.includes(c)).length,missing=s.filter(c=>c==='n').length,waiting=t.optional?0:t.counted.filter(p=>r.states[p]==='-').length,total=s.length+waiting,more=t.counted.filter(p=>portals.get(p)?.everywhere&&!'o/'.includes(r.states[p])).length;
        return{open,total,waiting,more,unknown:s.length-found-missing,nothing:!found&&!missing,css:total&&open===total?'full':open?'part':found?'closed':more?'else':'none'}};
        // The same count as Reading.Open.
        const opens=r=>Math.min(r.found,D.datasets.filter((d,p)=>d[0][0]==='A'&&r.states[p]==='o').length);
        const tile=(r,t)=>{const c=tally(r,t),b=el('button','th tile '+c.css+(t.optional?' opt':'')),i=el('i','i i-'+t.id);b.type='button';i.setAttribute('aria-hidden','true');
        b.append(i,el('b','',c.nothing?'–':t.optional?c.open:c.open+'/'+c.total));if(c.more)b.append(el('em','','+'+c.more));
        b.dataset.tip=t.name+': '+(c.nothing?W.unknown:(t.optional?c.open+' '+W.found:c.open+' '+W.of+' '+c.total+' '+W.open)+(c.unknown?' · '+c.unknown+' '+W.unknown:'')+(c.waiting?' · '+c.waiting+' '+W.waiting:''))+(c.more?' · +'+c.more+' '+W.more+' '+W.elsewhere:'');
        b.setAttribute('aria-label',r.name+', '+b.dataset.tip);b.setAttribute('aria-expanded','false');return b};
        // The names are there at once, their addresses when the file of the municipality arrives.
        const files=new Map(),file=istat=>{if(!files.has(istat))files.set(istat,iod.load('../data/municipalities/'+istat+'.json.gz').then(m=>new Map(m.datasets.map(d=>[d.id,d.link]))));return files.get(istat)};
        const says=(s,l)=>{const what=l&&'owxpe'.includes(s)?[l.period==='current'?'':l.period,l.format==='HTML'?W.page:l.format==='IMAGE'?W.image:l.format].filter(Boolean).join(' · '):'';return s==='o'?'✓ '+(what||states.o):states[s]+(what?' · '+what:'')};
        const panel=(r,t)=>{const tr=el('tr','panel'),box=el('div'),list=el('ul','rows');for(const p of t.places){const s=r.states[p],li=el('li'),text=el('span','ox'.includes(s)?s:'',says(s)),q=s==='/'?null:portals.get(p),only=q&&q.only&&s==='-',side=el('span');if(!only)side.append(text);
        if(q){const a=el('a','e',s==='o'?q.also:q.says);a.href=q.url.replace('{istat}',r.istat);a.target='_blank';a.rel='noopener noreferrer';side.append(a,el('small','',q.source))}
        li.append(el('span','name',D.datasets[p][1]+(t.counted.includes(p)||only?'':' ('+W.national+')')),side);list.append(li);
        file(r.istat).then(m=>{const l=m.get(D.datasets[p][0]);if(!l||!/^https?:/i.test(l.url))return;const a=el('a','',li.firstChild.textContent);a.href=l.url;a.target='_blank';a.rel='noopener noreferrer';li.firstChild.replaceWith(a);text.textContent=says(s,l)}).catch(()=>{})}
        box.append(el('b','',t.name),el('small','',t.about),list);const td=el('td');td.colSpan=D.scores?5:4;td.append(box);tr.append(td);return tr};
        const line=r=>{const tr=el('tr'),a=el('a','',r.name);a.href=r.istat+'.html';const tiles=el('div','tiles');let open=null;
        for(const t of themes){const b=tile(r,t);b.addEventListener('click',()=>{const was=open;if(open){open.b.setAttribute('aria-expanded','false');open.p.remove();open=null}
        if(was?.b!==b){open={b,p:panel(r,t)};b.setAttribute('aria-expanded','true');tr.after(open.p)}tr.classList.toggle('open',!!open)});tiles.append(b)}
        const data=cell('data',tiles);if(r.read)data.append(el('small','',r.found+' '+W.of+' '+r.expected+' '+W.mandatory+(r.found?', '+opens(r)+' '+W.opens:'')+(r.waiting?', '+r.waiting+' '+W.waiting:'')));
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
        form.hidden=false;form.addEventListener('submit',e=>e.preventDefault());form.addEventListener('input',apply);more.addEventListener('click',show);addEventListener('hashchange',read);read()})();
        """;

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
