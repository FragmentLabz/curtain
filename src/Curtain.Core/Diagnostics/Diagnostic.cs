using Curtain.Core.Text;

namespace Curtain.Core.Diagnostics;

public enum Severity
{
    Error,
    Warning,
    Note
}

// One problem found in the source. Code is a stable id like E0003, Message is
// the headline, Label is the note printed under the caret, Help is the fix.
public sealed record Diagnostic(
    Severity Severity,
    string Code,
    string Message,
    TextSpan Span,
    string? Label = null,
    string? Help = null)
{
    public static Diagnostic Error(string code, string message, TextSpan span,
        string? label = null, string? help = null)
    {
        return new Diagnostic(Severity.Error, code, message, span, label, help);
    }

    public static Diagnostic Warning(string code, string message, TextSpan span,
        string? label = null, string? help = null)
    {
        return new Diagnostic(Severity.Warning, code, message, span, label, help);
    }

    public override string ToString()
    {
        return $"{Severity.ToString().ToLowerInvariant()}[{Code}]: {Message}";
    }
}
