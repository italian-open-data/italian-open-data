namespace ItalianOpenData.Checks;

/// <summary>
/// Decides whether a text is a table: the same delimiter appears the same number of times
/// on (almost) every line. Quoted fields are honoured on each line.
/// </summary>
public static class CsvSniffer
{
    private const int MaxLines = 50;
    private const double MinConsistency = 0.8;
    private static readonly char[] Delimiters = [',', ';', '\t', '|'];

    public static bool LooksLikeCsv(string text) => DetectDelimiter(text) is not null;

    public static char? DetectDelimiter(string text)
    {
        var lines = text
            .Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Trim().Length > 0)
            .Take(MaxLines + 1)
            .ToList();

        // The sample may end in the middle of a line.
        if (lines.Count > MaxLines)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count < 2)
        {
            return null;
        }

        char? best = null;
        var bestScore = 0.0;
        foreach (var delimiter in Delimiters)
        {
            var counts = lines.Select(l => CountOutsideQuotes(l, delimiter)).ToList();
            var mode = counts
                .Where(c => c > 0)
                .GroupBy(c => c)
                .OrderByDescending(g => g.Count())
                .ThenByDescending(g => g.Key)
                .Select(g => g.Key)
                .FirstOrDefault();
            if (mode == 0)
            {
                continue;
            }

            var consistency = counts.Count(c => c == mode) / (double)counts.Count;
            if (consistency < MinConsistency)
            {
                continue;
            }

            var score = consistency * mode;
            if (score > bestScore)
            {
                bestScore = score;
                best = delimiter;
            }
        }

        return best;
    }

    private static int CountOutsideQuotes(string line, char delimiter)
    {
        var count = 0;
        var quoted = false;
        foreach (var c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == delimiter && !quoted)
            {
                count++;
            }
        }

        return count;
    }
}
