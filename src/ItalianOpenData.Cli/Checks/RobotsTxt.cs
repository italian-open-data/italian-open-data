namespace ItalianOpenData.Checks;

/// <summary>
/// A small robots.txt parser (RFC 9309): picks the group for our user agent (or "*"), then the
/// longest matching Allow/Disallow rule wins, Allow winning ties. Supports the '*' and '$' wildcards.
/// Also reads Crawl-delay (not in RFC 9309, but a site that asks for it is asking politely): the seconds to wait
/// between two requests, honoured up to <see cref="MaxCrawlDelay"/>.
/// </summary>
public sealed class RobotsTxt
{
    public static readonly RobotsTxt AllowAll = new([], null);

    /// <summary>A longer Crawl-delay is cut to this: the time budget of each run stops a very slow host anyway.</summary>
    public static readonly TimeSpan MaxCrawlDelay = TimeSpan.FromSeconds(120);

    private readonly List<(bool Allow, string Pattern)> _rules;

    private RobotsTxt(List<(bool Allow, string Pattern)> rules, TimeSpan? crawlDelay)
    {
        _rules = rules;
        CrawlDelay = crawlDelay;
    }

    /// <summary>The wait between two requests that the site asks for, if any.</summary>
    public TimeSpan? CrawlDelay { get; }

    /// <summary>The wait before the next request to this host: ours, or the site's if longer.</summary>
    public TimeSpan DelayAtLeast(TimeSpan ours) => CrawlDelay is { } asked && asked > ours ? asked : ours;

    public static RobotsTxt Parse(string content, string productToken)
    {
        var groups = new List<(List<string> Agents, List<(bool, string)> Rules, List<double> Delays)>();
        List<string>? agents = null;
        List<(bool, string)>? rules = null;
        List<double>? delays = null;
        var lastWasAgent = false;

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine;
            var hash = line.IndexOf('#');
            if (hash >= 0)
            {
                line = line[..hash];
            }

            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }

            var key = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();

            if (key == "user-agent")
            {
                if (!lastWasAgent || agents is null)
                {
                    agents = [];
                    rules = [];
                    delays = [];
                    groups.Add((agents, rules, delays));
                }

                agents.Add(value.ToLowerInvariant());
                lastWasAgent = true;
                continue;
            }

            lastWasAgent = false;
            if (rules is null)
            {
                continue;
            }

            if (key == "allow" && value.Length > 0)
            {
                rules.Add((true, value));
            }
            else if (key == "disallow" && value.Length > 0)
            {
                rules.Add((false, value));
            }
            else if (key == "crawl-delay"
                && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                && seconds > 0)
            {
                delays!.Add(seconds);
            }
        }

        var token = productToken.ToLowerInvariant();
        var specific = groups.Where(g => g.Agents.Any(a => a != "*" && token.Contains(a, StringComparison.Ordinal))).ToList();
        var chosen = specific.Count > 0 ? specific : groups.Where(g => g.Agents.Contains("*")).ToList();
        var delay = chosen.SelectMany(g => g.Delays).DefaultIfEmpty(0).Max();
        TimeSpan? crawlDelay = delay > 0 ? TimeSpan.FromSeconds(Math.Min(delay, MaxCrawlDelay.TotalSeconds)) : null;
        return new RobotsTxt(chosen.SelectMany(g => g.Rules).ToList(), crawlDelay);
    }

    public bool IsAllowed(Uri uri)
    {
        var path = uri.PathAndQuery;
        var bestLength = -1;
        var allowed = true;
        foreach (var (allow, pattern) in _rules)
        {
            if (!Matches(path, pattern))
            {
                continue;
            }

            if (pattern.Length > bestLength || (pattern.Length == bestLength && allow))
            {
                bestLength = pattern.Length;
                allowed = allow;
            }
        }

        return allowed;
    }

    internal static bool Matches(string path, string pattern)
    {
        var anchored = pattern.EndsWith('$');
        if (anchored)
        {
            pattern = pattern[..^1];
        }

        return Match(path, 0, pattern, 0, anchored);
    }

    private static bool Match(string path, int p, string pattern, int q, bool anchored)
    {
        while (q < pattern.Length)
        {
            if (pattern[q] == '*')
            {
                for (var i = p; i <= path.Length; i++)
                {
                    if (Match(path, i, pattern, q + 1, anchored))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (p >= path.Length || path[p] != pattern[q])
            {
                return false;
            }

            p++;
            q++;
        }

        return !anchored || p == path.Length;
    }
}
