namespace Oric;

public enum DiagnosticLevel
{
    Warning,
    Error,
}

/// <summary>
/// A single build message. <see cref="ToString"/> uses the canonical MSBuild form
/// <c>file(line,col): error ORIC000: message</c> so Visual Studio and <c>dotnet build</c>
/// surface problems in the Error List without any extra plumbing.
/// </summary>
public sealed record Diagnostic(
    DiagnosticLevel Level,
    string Code,
    string Message,
    string? File = null,
    int Line = 0,
    int? Column = null)
{
    public bool IsError => Level == DiagnosticLevel.Error;

    public override string ToString()
    {
        var severity = Level == DiagnosticLevel.Error ? "error" : "warning";
        return File is null
            ? $"{severity} {Code}: {Message}"
            : $"{File}({Line},{Column ?? 1}): {severity} {Code}: {Message}";
    }
}

public readonly record struct SourceLocation(string File, int Line, int Column = 1)
{
    public static readonly SourceLocation None = new(string.Empty, 0, 0);

    public bool IsKnown => Line > 0;
}

public sealed class DiagnosticBag
{
    private readonly List<Diagnostic> _items = [];

    public IReadOnlyList<Diagnostic> All => _items;

    public bool HasErrors => _items.Exists(static d => d.IsError);

    public int ErrorCount => _items.Count(static d => d.IsError);

    public int WarningCount => _items.Count(static d => !d.IsError);

    public void Error(string code, string message, SourceLocation location)
    {
        _items.Add(new Diagnostic(
            DiagnosticLevel.Error,
            code,
            message,
            location.IsKnown ? location.File : null,
            location.Line,
            location.IsKnown ? location.Column : null));
    }

    public void Error(string code, string message) =>
        _items.Add(new Diagnostic(DiagnosticLevel.Error, code, message));

    public void Warning(string code, string message, SourceLocation location)
    {
        _items.Add(new Diagnostic(
            DiagnosticLevel.Warning,
            code,
            message,
            location.IsKnown ? location.File : null,
            location.Line,
            location.IsKnown ? location.Column : null));
    }

    public void AddRange(IEnumerable<Diagnostic> diagnostics) => _items.AddRange(diagnostics);
}
