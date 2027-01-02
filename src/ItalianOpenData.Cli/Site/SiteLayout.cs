using System.Net;
using System.Text;

namespace ItalianOpenData.Site;

/// <summary>The frame shared by every page of the site: styles, navigation, footer and the tooltip and filter scripts.</summary>
public static class SiteLayout
{
    /// <summary>The pages in the navigation bar: file (from the root of the language), label in the page's language.</summary>
    public static IEnumerable<(string File, string Label)> Navigation =>
    [
        ("index.html", L.T("Overview", "Panoramica")),
        ("regions.html", L.T("Regions", "Regioni")),
        ("municipalities/index.html", L.T("Municipalities", "Comuni")),
        .. ScoreDisplay.Shown ? [("rankings.html", L.T("Rankings", "Classifiche"))] : Array.Empty<(string, string)>(),
        ("survey.html", L.T("Platform survey", "Piattaforme")),
        ("discoveries.html", L.T("Discoveries", "Scoperte")),
        ("links.html", L.T("Broken links", "Link rotti")),
        ("reasons.html", L.T("Why not updated", "Perché non si aggiorna")),
    ];

    /// <summary>The styles, shared by all the pages: repeated in each of the 7,900 they would weigh more than the data.</summary>
    public const string StyleSheet = "site.css";

    /// <summary>What the file of the styles holds: the rules below and the drawings of the themes.</summary>
    public static string Styles => Css + "\n" + Themes.Css();

    /// <summary>Changes with the styles, so that a browser does not use the ones of an older version.</summary>
    private static readonly string StyleVersion = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Styles)))[..8];

    /// <summary>The script of every page: the tooltips, the filters of the lists, and the item an address points to.</summary>
    public const string ScriptFile = "site.js";

    internal const string Script = """
        // The file of a municipality (docs/PLAN.md). GitHub Pages sends it as it is; a server that says "Content-Encoding: gzip" has it opened by the browser.
        const iod={load:async url=>{const r=await fetch(url);if(!r.ok)throw new Error(r.status);const a=await r.arrayBuffer(),h=new Uint8Array(a,0,2);
        return h[0]===31&&h[1]===139?new Response(new Blob([a]).stream().pipeThrough(new DecompressionStream('gzip'))).json():JSON.parse(new TextDecoder().decode(a))}};
        // A click on the name of a dataset lists its sources, from the file of the municipality: on its page and in the list of all of them.
        (()=>{const W={it:{timetable:'Orari',file:'Apri il file',page:'Consulta',json:'JSON',list:'Elenco completo',notices:'Avvisi',live:'Dati dal vivo',via:'attraverso',own:'Sito del comune',site:'Apri il sito',loading:'Carico le fonti…',failed:'Non è stato possibile caricare le fonti: ricarica la pagina.'},
        en:{timetable:'Timetable',file:'Open the file',page:'Look it up',json:'JSON',list:'The whole list',notices:'Notices',live:'Live data',via:'through',own:'Site of the municipality',site:'Open the site',loading:'Loading the sources…',failed:'The sources could not be loaded: reload the page.'}}[document.documentElement.lang==='it'?'it':'en'];
        const el=(tag,css,...children)=>{const e=document.createElement(tag);if(css)e.className=css;e.append(...children.filter(Boolean));return e};
        const links=all=>el('span','act',...all.filter(l=>/^https?:/i.test(l.url)).map(l=>{const a=el('a','',(l.text??W[l.kind]??l.kind)+(l.count>1?' ('+l.count+')':'')+(l.year?' '+l.year:''));a.href=l.url;a.target='_blank';a.rel='noopener noreferrer';return a}));
        const line=(css,name,says,all)=>el('div','',el('span','',el('i','dot'+css),el('b','',name),el('small','',says)),links(all));
        const source=s=>line(s.via?' p':s.state==='ok'?'':' x',s.kind==='municipality'||s.publisher.includes(s.name)?s.publisher:s.name+' · '+s.publisher,[s.period==='current'?'':s.period,s.format,s.says,s.via&&W.via+' '+s.via].filter(Boolean).join(' · '),s.links);
        const files=new Map(),file=url=>{if(!files.has(url))files.set(url,iod.load(url));return files.get(url)};
        document.addEventListener('click',e=>{const b=e.target.closest('button.n');if(!b)return;const li=b.closest('li'),open=b.getAttribute('aria-expanded')==='true';b.setAttribute('aria-expanded',String(!open));
        if(open){li.querySelector('.src')?.remove();return}
        const box=el('div','src',el('small','',W.loading));li.append(box);const url=b.closest('[data-file]').dataset.file;
        file(url).then(m=>{const d=m.datasets.find(d=>d.id===b.dataset.d),own=b.dataset.own,at=d.search?.section??d.page?.url??m.transparency_section??m.website;
        box.replaceChildren(...d.sources.map(source),...(own?[line(' no',W.own,own,at?[{kind:'site',url:at}]:[])]:[]))}).catch(()=>{files.delete(url);box.replaceChildren(el('small','',W.failed))})})})();
        (()=>{const tip=document.getElementById('tip');
        const show=(el,x,y)=>{tip.textContent=el.dataset.tip;tip.hidden=false;place(x,y)};
        const place=(x,y)=>{const w=tip.offsetWidth,h=tip.offsetHeight;tip.style.left=Math.min(x+14,innerWidth-w-8)+'px';tip.style.top=Math.min(y+14,innerHeight-h-8)+'px'};
        document.addEventListener('pointerover',e=>{const el=e.target.closest('[data-tip]');if(el)show(el,e.clientX,e.clientY);else tip.hidden=true});
        document.addEventListener('pointermove',e=>{if(!tip.hidden)place(e.clientX,e.clientY)});
        document.addEventListener('focusin',e=>{const el=e.target.closest('[data-tip]');if(el){const r=el.getBoundingClientRect();show(el,r.left,r.bottom)}else tip.hidden=true});
        document.addEventListener('focusout',()=>{tip.hidden=true});
        document.addEventListener('click',e=>{if(e.target.closest('button'))tip.hidden=true});
        for(const input of document.querySelectorAll('input[data-filter]')){const rows=[...document.querySelectorAll(input.dataset.filter)];
        input.hidden=false;input.addEventListener('input',()=>{const q=input.value.trim().toLowerCase();for(const r of rows)r.hidden=q!==''&&!r.textContent.toLowerCase().includes(q)})}
        const target=location.hash&&document.getElementById(location.hash.slice(1));if(target?.tagName==='DETAILS')target.open=true})();

        """;

    private static readonly string ScriptVersion = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Script)))[..8];

    private const string Css = """
        :root{color-scheme:light;--surface:#ffffff;--page:#f9f9f9;--ink:#191919;--ink-2:#666666;--grid:#e7e7e7;--axis:#c2c2c2;--border:rgba(11,11,11,.10);--accent:#257de0;--track:#cce3fd;--link:#1b64be}
        @media (prefers-color-scheme:dark){:root{color-scheme:dark;--surface:#191919;--page:#0b0b0b;--ink:#efefef;--ink-2:#9c9c9c;--grid:#303030;--axis:#474747;--border:rgba(255,255,255,.10);--accent:#338ced;--track:#0e3d7e;--link:#6aabf1}}
        *{box-sizing:border-box}
        body{margin:0;background:var(--page);color:var(--ink);font:16px/1.5 system-ui,-apple-system,"Segoe UI",sans-serif}
        .viz-root{background:var(--page);min-height:100vh}
        main{max-width:960px;margin:0 auto;padding:32px 20px 64px}
        a{color:var(--link)}
        h1{font-size:28px;margin:0 0 4px}
        h2{font-size:20px;margin:0 0 4px}
        .sub,.note{color:var(--ink-2)}
        .note{font-size:14px;margin:8px 0 0}
        section.card{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:20px;margin-top:20px}
        .kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:12px;margin-top:20px}
        .kpi{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:16px}
        .kpi .label{color:var(--ink-2);font-size:14px}
        .kpi .value{font-size:32px;font-weight:600;line-height:1.2}
        .kpi .detail{color:var(--ink-2);font-size:13px}
        .table-wrap{overflow-x:auto;-webkit-overflow-scrolling:touch}
        table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}
        th,td{text-align:left;padding:8px 8px 8px 0;border-bottom:1px solid var(--grid);vertical-align:middle}
        th{color:var(--ink-2);font-weight:500;font-size:14px}
        td.num,th.num{text-align:right}
        .meter{display:flex;align-items:center;gap:8px;min-width:140px}
        .meter .track{flex:1;height:8px;border-radius:4px;background:var(--track);overflow:hidden}
        .meter .fill{height:100%;border-radius:4px;background:var(--accent)}
        .meter .fig{width:3.2em;text-align:right}
        .bars{display:grid;grid-template-columns:minmax(96px,auto) minmax(60px,1fr) auto;gap:10px 12px;align-items:center;margin-top:12px}
        .bars .name small{display:block;color:var(--ink-2);font-size:12px}
        .bars .bar{height:12px;border-radius:0 4px 4px 0;background:var(--accent);min-width:2px}
        .bars .row{display:contents}
        .bars .fig{font-variant-numeric:tabular-nums;text-align:right;white-space:nowrap}
        .empty{color:var(--ink-2);font-style:italic;margin:12px 0 0}
        .legend{display:flex;flex-wrap:wrap;gap:12px;margin:8px 0;color:var(--ink-2);font-size:14px}
        .legend i{display:inline-block;width:12px;height:2px;vertical-align:middle;margin-right:6px}
        svg text{fill:var(--ink-2);font-size:12px}
        [data-tip]{cursor:default}
        [data-tip]:focus-visible{outline:2px solid var(--accent);outline-offset:2px}
        #tip{position:fixed;z-index:10;pointer-events:none;background:var(--surface);color:var(--ink);border:1px solid var(--border);border-radius:8px;padding:6px 10px;font-size:13px;box-shadow:0 4px 16px rgba(0,0,0,.15);max-width:320px}
        footer{color:var(--ink-2);font-size:14px;margin-top:32px}
        nav.site{display:flex;flex-wrap:wrap;gap:4px 18px;margin:0 0 24px;font-size:15px;border-bottom:1px solid var(--grid);padding-bottom:12px}
        nav.site a{text-decoration:none}
        nav.site a[aria-current]{font-weight:600;color:var(--ink)}
        nav.site .brand{font-weight:600;color:var(--ink);margin-right:8px}
        .st-unreadable{background:#fde2e1}
        @media (prefers-color-scheme:dark){.st-unreadable{background:#4a1717}}
        .badge{display:inline-block;padding:1px 8px;border-radius:10px;font-size:13px;line-height:1.5;border:1px solid var(--border);white-space:nowrap;background:var(--page)}
        .st-published{background:#d9f3e5}.st-missing{background:#fde2e1}.st-to_verify{background:#fdf0cc}.st-not_applicable{background:var(--grid)}
        .st-machine{background:#e8e2fb}
        @media (prefers-color-scheme:dark){.st-published{background:#0f3d27}.st-missing{background:#4a1717}.st-to_verify{background:#423208}.st-machine{background:#2d2356}}
        details{border-top:1px solid var(--grid);padding:10px 0}
        details:last-of-type{border-bottom:1px solid var(--grid)}
        summary{cursor:pointer}
        summary .badge{margin-left:6px}
        details .body{padding:8px 0 4px 18px}
        details ul{margin:6px 0;padding-left:20px}
        .mono{font-family:ui-monospace,SFMono-Regular,Menlo,Consolas,monospace;font-size:13px;word-break:break-all}
        small.sub,td small{color:var(--ink-2)}
        input.filter{width:100%;max-width:360px;padding:8px 10px;margin:12px 0 4px;border:1px solid var(--border);border-radius:8px;background:var(--surface);color:var(--ink);font:inherit}
        table.matrix td,table.matrix th{text-align:center;white-space:nowrap;font-size:13px;padding:6px 6px}
        table.matrix td:first-child,table.matrix th:first-child{text-align:left}
        .ok{color:#008a17}.bad{color:#d02f30}
        @media (prefers-color-scheme:dark){.ok{color:#0aac23}.bad{color:#eb6263}}
        .crumbs{font-size:14px;color:var(--ink-2);margin:0 0 4px}
        .nowrap{white-space:nowrap}
        ol.rank{list-style:none;margin:12px 0 0;padding:0;display:grid;grid-template-columns:2em minmax(120px,auto) minmax(60px,1fr) auto;gap:10px 12px;align-items:center}
        ol.rank .row{display:contents}
        ol.rank .pos{color:var(--ink-2);text-align:right;font-variant-numeric:tabular-nums}
        ol.rank .pos.top{color:var(--ink);font-weight:600}
        ol.rank .name small{display:block;color:var(--ink-2);font-size:12px}
        ol.rank .track{display:block}
        ol.rank .bar{display:block;height:12px;border-radius:0 4px 4px 0;background:var(--accent);min-width:2px}
        ol.rank .fig{font-variant-numeric:tabular-nums;text-align:right;font-weight:600}
        ol.rank .mbar{display:none}
        @media (max-width:560px){ol.rank{grid-template-columns:2em minmax(0,1fr) auto}ol.rank .track{display:none}ol.rank .mbar{display:block;height:8px;margin-top:4px;border-radius:0 4px 4px 0;background:var(--accent);min-width:2px}}
        .stack{display:flex;gap:2px;height:24px;margin:12px 0 4px;background:var(--surface)}
        .stack span{min-width:4px}
        .stack span:first-child{border-radius:4px 0 0 4px}.stack span:last-child{border-radius:0 4px 4px 0}
        .legend i.sw{width:12px;height:12px;border-radius:3px}
        .f1{background:#0e3d7e}.f2{background:#1b64be}.f3{background:#338ced}.f4{background:#84b9f3}.f0{background:#c2c2c2}
        @media (prefers-color-scheme:dark){.f1{background:#84b9f3}.f2{background:#519ced}.f3{background:#2370cd}.f4{background:#1757ac}.f0{background:#474747}}
        .stack.tall{height:32px}.stack.thin{height:16px;margin:0}.stack.thin span{min-width:2px}table.places td.wide{width:45%;min-width:140px}
        .b-full{background:#257de0}.b-partial{background:#00b894}.b-almost_nothing{background:#f2a600}.b-blocked{background:#ec4647}.b-no_answer{background:#6a4ce2}.b-not_yet_read{background:#c2c2c2}
        @media (prefers-color-scheme:dark){.b-full{background:#338ced}.b-partial{background:#00a888}.b-almost_nothing{background:#d28e05}.b-blocked{background:#d93a3b}.b-no_answer{background:#9887ef}.b-not_yet_read{background:#5c5c5c}}
        .hero{font-size:20px;margin:0 0 4px}.hero b{font-size:40px;line-height:1.1;margin-right:4px}
        i.sw{display:inline-block;width:12px;height:12px;border-radius:3px}
        table.groups{margin-top:8px}table.groups td:first-child{width:20px}table.groups td:nth-child(2) small{display:block}
        .podiums{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,380px),1fr));gap:20px 32px;margin-top:16px}
        .podiums h3{font-size:16px;margin:0 0 4px}
        .podiums ol{margin:0;padding:0;list-style:none}
        .podiums li{display:flex;justify-content:space-between;align-items:center;gap:12px;padding:8px 0;border-bottom:1px solid var(--grid)}
        .podiums li b{font-size:20px;font-variant-numeric:tabular-nums}
        .podiums small{display:block;color:var(--ink-2);font-size:13px}
        ul.buses{list-style:none;margin:8px 0 0;padding:0}ul.buses li{padding:12px 0;border-top:1px solid var(--grid)}ul.buses p{margin:4px 0}
        /* a theme: the colour of its tile tells its kind (mandatory, optional), its fill how much of it opens */
        .th{--kind:#1b64be;--on:#ffffff;--tint:#e6f0fd;display:inline-flex;align-items:center;justify-content:center;flex:none;border:1px solid var(--kind);border-radius:8px;color:var(--kind);background:var(--surface)}.th.opt{--kind:#a83279;--tint:#fbe8f3}
        @media (prefers-color-scheme:dark){.th{--kind:#519ced;--on:#0b0b0b;--tint:#10294a}.th.opt{--kind:#e0609f;--tint:#421a31}}
        .th.full{background:var(--kind);color:var(--on)}.th.part{background:var(--tint)}.th.closed{border:1px dashed #b45309;color:#b45309}.th.none{border-color:var(--grid);color:var(--ink-2)}.th.none i{opacity:.55}
        @media (prefers-color-scheme:dark){.th.closed{border-color:#e0a050;color:#e0a050}}
        /* the sources of a dataset: a label for each, violet when we reach it through a national portal */
        .chips{display:flex;flex-wrap:wrap;gap:6px;justify-content:flex-end}.chip{display:inline-block;vertical-align:middle;max-width:220px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;padding:2px 9px;border-radius:12px;font-size:13px;line-height:1.4;text-decoration:none;color:#1b4f96;background:#e6f0fd;border:1px solid #b5d0f0}.chip b{font-weight:600}a.chip:hover,a.chip:focus-visible{text-decoration:underline}
        .chip.p{color:#6d28d9;background:#f1ebfe;border:1px dashed #7c3aed}.chip.u{color:var(--ink-2);background:var(--surface);border-color:var(--axis)}.chip.x{color:#b45309;background:var(--surface);border:1px dashed #b45309}
        @media (prefers-color-scheme:dark){.chip{color:#a9cdf8;background:#10294a;border-color:#2b5587}.chip.p{color:#b9a2fb;background:#2a1d52;border-color:#8b5cf6}.chip.x{color:#e0a050;border-color:#e0a050}}
        button.n{flex:none;max-width:100%;margin:0;padding:0;border:0;background:none;color:var(--ink);font:inherit;text-align:left;cursor:pointer}button.n::before{content:"▸";display:inline-block;width:1em;color:var(--ink-2)}button.n[aria-expanded=true]::before{content:"▾"}button.n:hover{text-decoration:underline}button.n:focus-visible{outline:2px solid var(--accent);outline-offset:2px}
        .src{flex:0 0 100%;padding:2px 12px;border-radius:8px;background:var(--page)}.src>div{display:flex;flex-wrap:wrap;justify-content:space-between;gap:2px 16px;padding:8px 0;border-top:1px solid var(--grid)}.src>div:first-child{border-top:0}.src>div>span:first-child{flex:1 1 200px;color:var(--ink);text-align:left}.src small{display:block;color:var(--ink-2);font-size:13px}.src .act{display:flex;flex-wrap:wrap;gap:4px 12px}.src .act a{white-space:nowrap}
        .dot{display:inline-block;width:9px;height:9px;margin-right:7px;border-radius:50%;background:#1b64be}.dot.p{background:#7c3aed}.dot.x{background:#b45309}.dot.no{background:none;box-shadow:inset 0 0 0 2px var(--axis)}@media (prefers-color-scheme:dark){.dot{background:#519ced}.dot.p{background:#8b5cf6}.dot.x{background:#e0a050}}
        .rest{margin:8px 0 0;padding-top:8px;border-top:1px solid var(--grid);font-size:14px;color:var(--ink-2)}.rest b{font-weight:600}.rest a{color:inherit}
        .tiles{display:flex;gap:6px}.tile{flex-direction:column;gap:2px;width:44px;height:48px;padding:0;font:inherit}.tile i{width:20px;height:20px}.tile b{font-size:12px;line-height:1;font-variant-numeric:tabular-nums}
        button.tile{cursor:pointer}button.tile:hover,button.tile:focus-visible,button.tile[aria-expanded=true]{outline:2px solid var(--accent);outline-offset:1px}
        .legend .tile{margin-right:8px;vertical-align:middle}.legend .tile i{margin:0}
        .boxes{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));gap:16px;margin-top:16px;align-items:start}
        .box{border:1px solid var(--border);border-radius:12px;padding:16px}.box header{display:flex;gap:12px;align-items:center}.box header .th{width:40px;height:40px}.box header i{width:24px;height:24px}
        .box h3{flex:1;margin:0;font-size:17px;line-height:1.3}.box h3 small{font-weight:400;font-size:13px}.box header b{white-space:nowrap;font-variant-numeric:tabular-nums}
        ul.rows{list-style:none;margin:8px 0 0;padding:0}ul.rows li{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:4px 12px;padding:7px 0;border-top:1px solid var(--grid);font-size:15px}ul.rows li:first-child{border-top:0}
        ul.rows>li>span{color:var(--ink-2);font-size:14px;text-align:right}ul.rows>li>.name{color:var(--ink);font-size:15px;text-align:left}ul.rows>li>.chips{flex:1 1 auto}
        table.list tr.panel td{padding:0 0 14px;border-bottom:1px solid var(--grid)}table.list tr.open td{border-bottom:0}.panel>td>div{background:var(--page);border-radius:10px;padding:12px 16px}
        .g-full{background:#dceafc}.g-partial{background:#d5f4ec}.g-almost_nothing{background:#fdf0cc}.g-blocked{background:#fde2e1}.g-no_answer{background:#e8e2fb}
        @media (prefers-color-scheme:dark){.g-full{background:#0e3563}.g-partial{background:#0a3f35}.g-almost_nothing{background:#423208}.g-blocked{background:#4a1717}.g-no_answer{background:#2d2356}}
        form.filters{display:grid;grid-template-columns:repeat(auto-fill,minmax(160px,1fr));gap:12px;margin-bottom:12px}
        form.filters[hidden]{display:none}
        form.filters label{font-size:13px;color:var(--ink-2)}
        form.filters .wide{grid-column:span 2}
        form.filters input,form.filters select,#more{display:block;width:100%;height:40px;padding:0 10px;margin-top:4px;border:1px solid var(--border);border-radius:8px;background:var(--surface);color:var(--ink);font:inherit;font-size:16px}
        #more{width:auto;padding:0 20px;cursor:pointer}#more[hidden]{display:none}
        .count{font-weight:600;margin:12px 0 4px}
        table.list td{vertical-align:top;padding:12px 12px 12px 0}
        table.list td small{display:block;font-size:13px}
        table.list .data small{margin-top:4px}
        table.list .num{white-space:nowrap}
        @media (max-width:820px){table.list thead{display:none}table.list tr{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:6px 12px;padding:14px 0;border-bottom:1px solid var(--grid)}table.list td{border:0;padding:0}table.list .data,table.list .outcome{grid-column:1/-1}table.list .points{grid-column:2;grid-row:1;font-weight:600}table.list tr.open{border-bottom:0}table.list tr.panel{display:block;padding:0}table.list tr.panel td{display:block;padding:0 0 14px;border-bottom:0}.tile{flex:0 1 44px;min-width:0}}
        section.card>p:first-child{margin-top:0}
        section.card>p:last-child{margin-bottom:0}
        """;

    /// <param name="prefix">The way back to the root of the site from this page: "" or "../".</param>
    /// <param name="current">The navigation entry of this page, by file.</param>
    public static void Open(StringBuilder b, string title, string description, string prefix, string? current)
    {
        b.Append($"<!DOCTYPE html>\n<html lang=\"{L.Code}\">\n<head>\n<meta charset=\"utf-8\">\n");
        b.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        b.Append($"<title>{E(title)}</title>\n<meta name=\"description\" content=\"{E(description)}\">\n");
        b.Append($"<link rel=\"stylesheet\" href=\"{prefix}{StyleSheet}?v={StyleVersion}\">\n<script defer src=\"{prefix}{ScriptFile}?v={ScriptVersion}\"></script>\n</head>\n<body>\n<div class=\"viz-root\">\n<main>\n");
        b.Append($"<nav class=\"site\" aria-label=\"{L.T("Site", "Sito")}\"><a class=\"brand\" href=\"{prefix}index.html\">Italian Open Data</a>");
        foreach (var (file, label) in Navigation)
        {
            b.Append($"<a href=\"{prefix}{file}\"{(file == current ? " aria-current=\"page\"" : "")}>{E(label)}</a>");
        }

        b.Append("</nav>\n");
    }

    public static void Close(StringBuilder b)
    {
        b.Append(L.T(
            "<footer><p>Italian Open Data is a civic, independent project. It is not affiliated with any public administration. Data is linked from its official sources; we only store descriptions, check results and file fingerprints.</p></footer>\n",
            "<footer><p>Italian Open Data è un progetto civico e indipendente, non legato ad alcuna pubblica amministrazione. I dati sono collegati dalle fonti ufficiali; conserviamo solo descrizioni, esiti dei controlli e impronte dei file.</p></footer>\n"));
        b.Append("""
            </main>
            </div>
            <div id="tip" role="tooltip" hidden></div>
            </body>
            </html>

            """);
    }

    /// <summary>A text box that hides the elements matching <paramref name="selector"/> whose text does not contain what is typed. Hidden without JavaScript.</summary>
    public static void Filter(StringBuilder b, string selector, string placeholder) =>
        b.Append($"<input class=\"filter\" type=\"search\" hidden data-filter=\"{E(selector)}\" placeholder=\"{E(placeholder)}\" aria-label=\"{E(placeholder)}\">");

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
