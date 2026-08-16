using System.Collections;
using Curtain.Core.Text;

namespace Curtain.Core.Diagnostics;

/// <summary>
/// Collects diagnostics across every compiler phase.
///
/// Passing one bag through lexer -> parser -> analyser means the user sees
/// every problem in one run, rather than fixing one, recompiling, and being
/// told about the next. That is a real UX difference and it costs nothing.
/// </summary>
public sealed class DiagnosticBag : IEnumerable<Diagnostic>
{
    private readonly List<Diagnostic> _diagnostics = [];

    public int Count => _diagnostics.Count;
    public bool HasErrors => _diagnostics.Any(d => d.Severity == Severity.Error);

    public void Report(Diagnostic diagnostic) => _diagnostics.Add(diagnostic);

    public void ReportError(string code, string message, TextSpan span,
        string? label = null, string? help = null) =>
        Report(Diagnostic.Error(code, message, span, label, help));

    public void ReportWarning(string code, string message, TextSpan span,
        string? label = null, string? help = null) =>
        Report(Diagnostic.Warning(code, message, span, label, help));

    /// <summary>Diagnostics in source order, so output reads top to bottom.</summary>
    public IReadOnlyList<Diagnostic> Sorted() =>
        [.. _diagnostics.OrderBy(d => d.Span.Start).ThenBy(d => d.Span.Length)];

    public IEnumerator<Diagnostic> GetEnumerator() => _diagnostics.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
