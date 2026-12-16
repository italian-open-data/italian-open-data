namespace ItalianOpenData.Checks;

/// <summary>
/// A small robots.txt parser (RFC 9309): picks the group for our user agent (or "*"), then the
/// longest matching Allow/Disallow rule wins, Allow winning ties. Supports the '*' and '$' wildcards.
/// </summary>
public sealed class RobotsTxt
{
    public static readonly RobotsTxt AllowAll = new([]);

    private readonly List<(bool Allow, string Pattern)> _rules;

    private RobotsTxt(List<(bool Allow, string Pattern)> rules) => _rules = rules;

    public static RobotsTxt Parse(string content, string productToken)
    {
        var groups = new List<(List<string> Agents, List<(bool, string)> Rules)>();
        List<string>? agents = null;
        List<(bool, string)>? rules = null;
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
                    groups.Add((agents, rules));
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
        }

        var token = productToken.ToLowerInvariant();
        var specific = groups.Where(g => g.Agents.Any(a => a != "*" && token.Contains(a, StringComparison.Ordinal))).ToList();
        var chosen = specific.Count > 0 ? specific : groups.Where(g => g.Agents.Contains("*")).ToList();
        return new RobotsTxt(chosen.SelectMany(g => g.Rules).ToList());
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
