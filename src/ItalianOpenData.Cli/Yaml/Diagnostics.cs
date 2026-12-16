namespace ItalianOpenData.Yaml;

public enum Severity
{
    Error,
    Warning,
}

public sealed record Diagnostic(Severity Severity, string File, int Line, int Column, string Message)
{
    public override string ToString()
    {
        var where = Line > 0 ? $"{File}:{Line}:{Column}" : File;
        return $"{where}: {(Severity == Severity.Error ? "error" : "warning")}: {Message}";
    }

    /// <summary>Formats the diagnostic as a GitHub Actions workflow command, so it shows up as an annotation.</summary>
    public string ToGitHubAnnotation()
    {
        var kind = Severity == Severity.Error ? "error" : "warning";
        var location = Line > 0 ? $"file={File},line={Line},col={Column}" : $"file={File}";
        return $"::{kind} {location}::{Message}";
    }
}

/// <summary>Collects errors and warnings found while loading and validating the repository.</summary>
public sealed class Diagnostics
{
    private readonly List<Diagnostic> _items = [];

    public IReadOnlyList<Diagnostic> Items => _items;

    public int ErrorCount => _items.Count(d => d.Severity == Severity.Error);

    public int WarningCount => _items.Count(d => d.Severity == Severity.Warning);

    public bool HasErrors => ErrorCount > 0;

    public void Error(string file, int line, int column, string message) =>
        _items.Add(new Diagnostic(Severity.Error, file, line, column, message));

    public void Warning(string file, int line, int column, string message) =>
        _items.Add(new Diagnostic(Severity.Warning, file, line, column, message));

    public void Error(string file, string message) => Error(file, 0, 0, message);

    public void Warning(string file, string message) => Warning(file, 0, 0, message);
}
