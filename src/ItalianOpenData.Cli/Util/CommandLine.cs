namespace ItalianOpenData.Util;

/// <summary>One command with its arguments: a step, when the command line has several.</summary>
public sealed record CommandStep(string Command, IReadOnlyList<string> Positional, IReadOnlyDictionary<string, string> Options)
{
    /// <summary>The work it does on the database: the links are the one of `run`, which then builds the site.</summary>
    public string Work => Command == "run" ? "check" : Command;
}

/// <summary>
/// The arguments of the program: one command, or several joined by "then", as in "iod survey --budget 45 then discover then run".
/// Those share one reading of the database and one save, which are most of the time of an update with little to do.
/// </summary>
public static class CommandLine
{
    private const string Then = "then";

    /// <summary>The commands that can be joined: each learns something and leaves it to the next.</summary>
    private static readonly string[] Joinable = ["survey", "discover", "apply", "transit", "national", "services", "check", "run"];

    /// <summary>What is about the whole command line, wherever it is written.</summary>
    private static readonly string[] Shared = ["root", "today", "database", "commit", "run", "skip", "save-after", "pages"];

    private static readonly string[] Known =
    [
        .. Shared, "only", "delay", "timeout", "max-mb", "province", "istat", "max-age", "max-age-stable", "budget", "slow", "out", "allow-drops", "language",
    ];

    /// <summary>The steps, or what is wrong with them.</summary>
    public static (IReadOnlyList<CommandStep> Steps, string? Problem) Parse(IReadOnlyList<string> args)
    {
        var parts = new List<List<string>> { new() };
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == Then && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal)))
            {
                parts.Add([]);
            }
            else
            {
                parts[^1].Add(args[i]);
                if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Count)
                {
                    parts[^1].Add(args[++i]); // the value of an option, whatever it is
                }
            }
        }

        var steps = new List<(string Command, List<string> Positional, Dictionary<string, string> Options)>();
        var shared = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (part.Count == 0 || part[0].StartsWith("--", StringComparison.Ordinal))
            {
                return ([], $"'{Then}' joins two commands");
            }

            var (positional, options) = (new List<string>(), new Dictionary<string, string>(StringComparer.Ordinal));
            for (var i = 1; i < part.Count; i++)
            {
                if (!part[i].StartsWith("--", StringComparison.Ordinal))
                {
                    positional.Add(part[i]);
                    continue;
                }

                var name = part[i][2..];
                if (i + 1 >= part.Count)
                {
                    return ([], $"option --{name} needs a value");
                }

                if (!Known.Contains(name))
                {
                    return ([], $"unknown option --{name}");
                }

                (Shared.Contains(name) ? shared : options)[name] = part[++i];
            }

            steps.Add((part[0], positional, options));
        }

        if (steps.Count > 1 && steps.Find(s => !Joinable.Contains(s.Command)).Command is { } alone)
        {
            return ([], $"'{alone}' cannot be joined with other commands");
        }

        if (steps.FindIndex(s => s.Command == "run") is >= 0 and var end && end < steps.Count - 1)
        {
            return ([], "'run' ends with the site: nothing can come after it");
        }

        return (steps.Select(s => new CommandStep(s.Command, s.Positional, s.Options.Concat(shared).ToDictionary(StringComparer.Ordinal))).ToList(), null);
    }
}
