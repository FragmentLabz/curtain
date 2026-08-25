using System.Collections;
using Curtain.Core.Text;

namespace Curtain.Core.Diagnostics;

// Collects diagnostics from every compiler phase, so one run reports
// everything rather than stopping at the first problem.
public sealed class DiagnosticBag : IEnumerable<Diagnostic>
{
    private readonly List<Diagnostic> _diagnostics = new List<Diagnostic>();

    public int Count
    {
        get { return _diagnostics.Count; }
    }

    public bool HasErrors
    {
        get
        {
            foreach (var d in _diagnostics)
            {
                if (d.Severity == Severity.Error) return true;
            }

            return false;
        }
    }

    public void Report(Diagnostic diagnostic)
    {
        _diagnostics.Add(diagnostic);
    }

    public void ReportError(string code, string message, TextSpan span,
        string? label = null, string? help = null)
    {
        Report(Diagnostic.Error(code, message, span, label, help));
    }

    public void ReportWarning(string code, string message, TextSpan span,
        string? label = null, string? help = null)
    {
        Report(Diagnostic.Warning(code, message, span, label, help));
    }

    // Diagnostics in source order, so output reads top to bottom. Insertion
    // sort keeps equal spans in the order they were reported.
    public IReadOnlyList<Diagnostic> Sorted()
    {
        var sorted = new List<Diagnostic>(_diagnostics);

        for (var i = 1; i < sorted.Count; i++)
        {
            var current = sorted[i];
            var j = i - 1;

            while (j >= 0 && ComesAfter(sorted[j], current))
            {
                sorted[j + 1] = sorted[j];
                j--;
            }

            sorted[j + 1] = current;
        }

        return sorted;
    }

    private static bool ComesAfter(Diagnostic a, Diagnostic b)
    {
        if (a.Span.Start != b.Span.Start) return a.Span.Start > b.Span.Start;
        return a.Span.Length > b.Span.Length;
    }

    public IEnumerator<Diagnostic> GetEnumerator()
    {
        return _diagnostics.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
