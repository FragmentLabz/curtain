using Curtain.Core.Text;

namespace Curtain.Core.Diagnostics;

public enum Severity
{
    Error,
    Warning,
    Note
}

/// <summary>
/// One problem found in the source.
///
/// The shape here is deliberately Rust-flavoured, because that style of
/// diagnostic is the clearest one anybody has shipped:
///
///   - <see cref="Code"/>   a stable identifier the docs can explain (E0003)
///   - <see cref="Message"/> the headline, stated as what went wrong
///   - <see cref="Label"/>   the short note printed under the caret
///   - <see cref="Help"/>    how to fix it
///
/// Filling in Label and Help is what separates "syntax error" from a message
/// that actually teaches the user something.
/// </summary>
public sealed record Diagnostic(
    Severity Severity,
    string Code,
    string Message,
    TextSpan Span,
    string? Label = null,
    string? Help = null)
{
    public static Diagnostic Error(string code, string message, TextSpan span,
        string? label = null, string? help = null) =>
        new(Severity.Error, code, message, span, label, help);

    public static Diagnostic Warning(string code, string message, TextSpan span,
        string? label = null, string? help = null) =>
        new(Severity.Warning, code, message, span, label, help);

    public override string ToString() => $"{Severity.ToString().ToLowerInvariant()}[{Code}]: {Message}";
}
