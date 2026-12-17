using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Site;

/// <summary>
/// Why a municipality, or some of its data, is not up to date, grouped by who must act:
/// the municipality must let programs in, the municipality must fix its site, we must write code,
/// or nobody (a temporary failure we try again later).
/// </summary>
public static class ReasonsPage
{
    /// <summary>The longest wait between two tries of a temporary failure, as the update run uses it.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>Where the problem was met: the website or portal (survey), the dataset search (discover), the files (check).</summary>
    public enum Scope
    {
        Site,
        Search,
        Files,
    }

    /// <summary>One reason one municipality is not up to date. For files, Count is the number of links with that reason.</summary>
    public sealed record Issue(string IstatCode, string Name, string Province, Scope Scope, Reason Reason, int Failures, DateTimeOffset LastTry, DateTimeOffset? FailingSince, int Count, string? Detail)
    {
        public Remedy Remedy => Reasons.RemedyOf(Reason, Failures);
    }

    public static List<Issue> Collect(SitePages.Inputs input)
    {
        var province = input.Scores.Municipalities.ToDictionary(m => m.IstatCode, m => m.Province, StringComparer.Ordinal);
        string ProvinceOf(string istat) => province.GetValueOrDefault(istat) ?? "";
        var issues = new List<Issue>();

        foreach (var e in input.Survey?.Municipalities ?? [])
        {
            var reason = e.ReasonOf();
            if (reason != Reason.Ok)
            {
                issues.Add(new Issue(e.IstatCode, e.Name, ProvinceOf(e.IstatCode), Scope.Site, reason, Math.Max(1, e.Failures), e.SurveyedAt, null, 1, e.Problem ?? e.TransparencyPlatform ?? e.WebsitePlatform));
            }
        }

        foreach (var d in input.Discoveries?.Municipalities ?? [])
        {
            var attempt = d.Attempt();
            if (attempt.Reason != Reason.Ok)
            {
                issues.Add(new Issue(d.IstatCode, d.Name, ProvinceOf(d.IstatCode), Scope.Search, attempt.Reason, Math.Max(1, attempt.Failures), attempt.At, null, 1, d.Problem));
            }
        }

        foreach (var m in input.Scores.Municipalities)
        {
            var links = m.Datasets.SelectMany(d => d.LinkProblems)
                .Select(p => p.Url).Distinct(StringComparer.Ordinal)
                .Select(url => input.State.Urls.GetValueOrDefault(url))
                .OfType<Checks.UrlState>()
                .Select(s => (State: s, Attempt: s.Attempt()))
                .Where(x => x.Attempt.Reason != Reason.Ok);
            foreach (var group in links.GroupBy(x => x.Attempt.Reason))
            {
                var list = group.ToList();
                var failures = Math.Max(1, list.Max(x => x.Attempt.Failures)); // records written before failures were counted
                var since = list.Min(x => x.State.FailingSince);
                var last = list.Max(x => x.Attempt.At);
                issues.Add(new Issue(m.IstatCode, m.Name, m.Province, Scope.Files, group.Key, failures, last, since, list.Count, list.Count == 1 ? list[0].State.Problem : null));
            }
        }

        return issues;
    }

    public static string Page(SitePages.Inputs input)
    {
        var issues = Collect(input);
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Why not updated — Italian Open Data", "Perché non si aggiorna — Italian Open Data"), L.T("Why some municipalities or data cannot be updated, and who must act.", "Perché alcuni comuni o dati non si possono aggiornare, e chi deve agire."), "", "reasons.html");
        b.Append($"<h1>{L.T("Why not updated", "Perché non si aggiorna")}</h1>");
        b.Append($"<p class=\"sub\">{L.T("Every municipality or file the tool could not read at its last try, with the reason. The reason says who must act: the municipality, when its site closes the door to programs or has broken links; us, when a platform needs an adapter; nobody, when a site failed for a moment and the tool tries again later.", "Ogni comune o file che lo strumento non è riuscito a leggere all'ultimo tentativo, con il motivo. Il motivo dice chi deve agire: il comune, quando il suo sito chiude la porta ai programmi o ha link rotti; noi, quando una piattaforma ha bisogno di un adattatore; nessuno, quando un sito non ha risposto per un momento e lo strumento riprova più tardi.")}</p>");

        var remedies = new[] { Remedy.AskPermission, Remedy.FixSite, Remedy.OurWork, Remedy.Wait };
        b.Append("<div class=\"kpis\">");
        foreach (var remedy in remedies)
        {
            var count = issues.Where(i => i.Remedy == remedy).Select(i => i.IstatCode).Distinct(StringComparer.Ordinal).Count();
            b.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\"><div class=\"label\">{E(Title(remedy))}</div><div class=\"value\">{count}</div><div class=\"detail\">{E(L.T("municipalities", "comuni"))}</div></div>");
        }

        b.Append("</div>");

        foreach (var remedy in remedies)
        {
            var rows = issues.Where(i => i.Remedy == remedy)
                .OrderBy(i => i.Province, StringComparer.Ordinal).ThenBy(i => i.Name, StringComparer.Ordinal).ThenBy(i => i.Scope)
                .ToList();
            var id = "r-" + EnumText.ToSnake(remedy);
            var municipalities = rows.Select(i => i.IstatCode).Distinct(StringComparer.Ordinal).Count();
            b.Append(CultureInfo.InvariantCulture, $"<section class=\"card\" id=\"{id}\"><h2>{E(Title(remedy))} · {municipalities}</h2><p>{Explain(remedy)}</p>");
            if (rows.Count == 0)
            {
                b.Append($"<p class=\"empty\">{L.T("None.", "Nessuno.")}</p></section>");
                continue;
            }

            SiteLayout.Filter(b, $"#{id} tbody tr", L.T("Filter by name, province or reason", "Filtra per nome, provincia o motivo"));
            var when = remedy == Remedy.Wait ? L.T("Next try", "Prossimo tentativo") : L.T("Last try", "Ultimo tentativo");
            b.Append($"<div class=\"table-wrap\"><table><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Province", "Provincia")}</th><th>{L.T("Where", "Dove")}</th><th>{L.T("Reason", "Motivo")}</th><th>{L.T("Failed tries in a row", "Tentativi falliti di fila")}</th><th>{when}</th><th>{L.T("Details", "Dettagli")}</th></tr></thead><tbody>");
            foreach (var i in rows)
            {
                var name = input.Scores.Municipalities.Any(m => m.IstatCode == i.IstatCode) ? $"<a href=\"{SitePages.MunicipalityFile(i.IstatCode)}\">{E(i.Name)}</a>" : E(i.Name);
                var where = i.Scope == Scope.Files ? $"{ScopeLabel(i.Scope)} ({i.Count})" : ScopeLabel(i.Scope);
                var date = remedy == Remedy.Wait ? i.LastTry + Reasons.RetryAfter(i.Reason, i.Failures, MaxAge) : i.LastTry;
                var since = i.FailingSince is { } s ? $" · {L.T("failing since", "non funziona dal")} {s:yyyy-MM-dd}" : "";
                b.Append(CultureInfo.InvariantCulture, $"<tr><td>{name}</td><td>{E(i.Province)}</td><td>{E(where)}</td><td><span class=\"badge\">{E(ReasonLabel(i.Reason))}</span></td><td class=\"num\">{i.Failures}</td><td>{date:yyyy-MM-dd HH:mm}{E(since)}</td><td>{E(Short(i.Detail ?? ""))}</td></tr>");
            }

            b.Append("</tbody></table></div></section>");
        }

        SiteLayout.Close(b);
        return b.ToString();
    }

    public static string Title(Remedy remedy) => remedy switch
    {
        Remedy.AskPermission => L.T("Ask for access", "Chiedere l'accesso"),
        Remedy.FixSite => L.T("The municipality must fix its site", "Il comune deve correggere il sito"),
        Remedy.OurWork => L.T("Our work", "Lavoro nostro"),
        Remedy.Wait => L.T("Temporary: we try again", "Temporaneo: riproviamo"),
        _ => L.T("Up to date", "Aggiornato"),
    };

    private static string Explain(Remedy remedy) => remedy switch
    {
        Remedy.AskPermission => L.T(
            "The site closes the door to programs: robots.txt forbids them, an anti-bot page stops them, the server refuses them, or it has not answered for several tries in a row (it may block the servers the tool runs on). These municipalities, or their vendor, must be contacted: public data must be readable by programs too. Until then these data score zero.",
            "Il sito chiude la porta ai programmi: il robots.txt li vieta, una pagina anti-bot li ferma, il server li rifiuta, oppure non risponde da diversi tentativi di fila (potrebbe bloccare i server su cui gira lo strumento). Questi comuni, o il loro fornitore, vanno contattati: i dati pubblici devono essere leggibili anche dai programmi. Fino ad allora questi dati valgono zero."),
        Remedy.FixSite => L.T(
            "The site answers, but what it publishes is wrong: addresses that no longer exist (often files moved by a new version of the site), no link to Amministrazione trasparente on the home page, or files that cannot be opened. The municipality must fix the links or the files; we may also need to update the record with the new address.",
            "Il sito risponde, ma ciò che pubblica è sbagliato: indirizzi che non esistono più (spesso file spostati da una nuova versione del sito), nessun link all'Amministrazione trasparente nella home page, o file che non si aprono. Il comune deve correggere i link o i file; anche noi potremmo dover aggiornare la scheda con il nuovo indirizzo."),
        Remedy.OurWork => L.T(
            "The site is open, but the tool does not yet know how to read it: the platform is unknown, or it has no adapter yet. This is work for the project: study the platform and write its adapter.",
            "Il sito è aperto, ma lo strumento non sa ancora leggerlo: la piattaforma è sconosciuta, o non ha ancora un adattatore. Questo è lavoro per il progetto: studiare la piattaforma e scriverne l'adattatore."),
        _ => L.T(
            $"The site did not answer, answered with an error, or asked to slow down. The tool tries again after an hour, then waits twice as long at every new failure. After {Reasons.PersistentAfter} failures in a row the municipality moves to \"Ask for access\".",
            $"Il sito non ha risposto, ha risposto con un errore, o ha chiesto di rallentare. Lo strumento riprova dopo un'ora, poi aspetta il doppio a ogni nuovo fallimento. Dopo {Reasons.PersistentAfter} fallimenti di fila il comune passa a \"Chiedere l'accesso\"."),
    };

    public static string ReasonLabel(Reason reason) => reason switch
    {
        Reason.RobotsTxt => L.T("robots.txt forbids it", "lo vieta il robots.txt"),
        Reason.AntiBot => L.T("anti-bot page", "pagina anti-bot"),
        Reason.Refused => L.T("access denied", "accesso negato"),
        Reason.NotFound => L.T("address not found", "indirizzo inesistente"),
        Reason.NoTransparencyLink => L.T("no transparency link", "nessun link alla trasparenza"),
        Reason.Unreadable => L.T("file cannot be read", "file illeggibile"),
        Reason.UnknownPlatform => L.T("unknown platform", "piattaforma sconosciuta"),
        Reason.NoAdapter => L.T("no adapter yet", "manca l'adattatore"),
        Reason.RateLimited => L.T("too many requests", "troppe richieste"),
        Reason.ServerError => L.T("server error", "errore del server"),
        Reason.Unreachable => L.T("no answer", "nessuna risposta"),
        Reason.Incomplete => L.T("incomplete search", "ricerca incompleta"),
        _ => L.T("ok", "ok"),
    };

    private static string ScopeLabel(Scope scope) => scope switch
    {
        Scope.Site => L.T("website or portal", "sito o portale"),
        Scope.Search => L.T("dataset search", "ricerca dei dati"),
        _ => L.T("files", "file"),
    };

    private static string Short(string text) => text.Length <= 120 ? text : text[..117] + "…";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
