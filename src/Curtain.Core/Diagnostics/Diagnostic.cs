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
public class Diagnostic
{
    public Severity Severity;
    public string Code;
    public string Message;
    public TextSpan Span;

    // Both may be null, which means "do not print this part".
    public string? Label;
    public string? Help;

    public Diagnostic(Severity severity, string code, string message, TextSpan span,
        string? label, string? help)
    {
        Severity = severity;
        Code = code;
        Message = message;
        Span = span;
        Label = label;
        Help = help;
    }

    public static Diagnostic Error(string code, string message, TextSpan span,
        string? label, string? help)
    {
        return new Diagnostic(Severity.Error, code, message, span, label, help);
    }

    public static Diagnostic Warning(string code, string message, TextSpan span,
        string? label, string? help)
    {
        return new Diagnostic(Severity.Warning, code, message, span, label, help);
    }

    public override string ToString()
    {
        string severity = Severity.ToString().ToLowerInvariant();

        return severity + "[" + Code + "]: " + Message;
    }
}
