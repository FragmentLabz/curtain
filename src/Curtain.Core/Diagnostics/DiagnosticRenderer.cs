using System.Text;
using Curtain.Core.Text;

namespace Curtain.Core.Diagnostics;

// Prints a diagnostic as a headline, the source line it came from, a caret
// under the offending characters, and an optional help line.
public sealed class DiagnosticRenderer(SourceText source, bool useColor = true)
{
    private const int TabWidth = 4;

    // ANSI escapes, kept local rather than pulling in a dependency.
    private const string Reset = "\u001b[0m";
    private const string Bold = "\u001b[1m";
    private const string Red = "\u001b[31m";
    private const string Yellow = "\u001b[33m";
    private const string Blue = "\u001b[94m";
    private const string Cyan = "\u001b[36m";

    private string C(string code)
    {
        return useColor ? code : string.Empty;
    }

    public string Render(IEnumerable<Diagnostic> diagnostics)
    {
        var sb = new StringBuilder();
        var list = new List<Diagnostic>();
        foreach (var d in diagnostics) list.Add(d);

        for (var i = 0; i < list.Count; i++)
        {
            if (i > 0) sb.AppendLine();
            sb.Append(Render(list[i]));
        }

        return sb.ToString();
    }

    public string Render(Diagnostic diagnostic)
    {
        var sb = new StringBuilder();

        string severityColor;
        string severityText;

        switch (diagnostic.Severity)
        {
            case Severity.Error:
                severityColor = Red;
                severityText = "error";
                break;
            case Severity.Warning:
                severityColor = Yellow;
                severityText = "warning";
                break;
            default:
                severityColor = Blue;
                severityText = "note";
                break;
        }

        var lineIndex = source.GetLineIndex(diagnostic.Span.Start);
        var lineNumber = lineIndex + 1;
        var column = source.GetColumn(diagnostic.Span.Start);
        var gutterWidth = lineNumber.ToString().Length;
        var pad = new string(' ', gutterWidth);

        sb.Append($"{C(Bold)}{C(severityColor)}{severityText}[{diagnostic.Code}]{C(Reset)}");
        sb.AppendLine($"{C(Bold)}: {diagnostic.Message}{C(Reset)}");

        sb.AppendLine($"{pad}{C(Blue)} ┌─{C(Reset)} {source.FileName}:{lineNumber}:{column}");
        sb.AppendLine($"{pad}{C(Blue)} │{C(Reset)}");

        var rawLine = source.GetLineText(lineIndex);
        var (displayLine, caretStart, caretLength) = LayOutCaret(rawLine, lineIndex, diagnostic.Span);

        sb.AppendLine($"{C(Blue)}{lineNumber} │{C(Reset)} {displayLine}");

        var carets = new string('^', Math.Max(1, caretLength));
        var caretLine = new string(' ', caretStart) + carets;
        var label = diagnostic.Label is null ? string.Empty : " " + diagnostic.Label;

        sb.AppendLine($"{pad}{C(Blue)} │{C(Reset)} {C(severityColor)}{caretLine}{label}{C(Reset)}");

        if (diagnostic.Help != null)
        {
            sb.AppendLine($"{pad}{C(Blue)} │{C(Reset)}");
            sb.AppendLine($"{pad}{C(Blue)} ={C(Reset)} {C(Bold)}{C(Cyan)}help{C(Reset)}: {diagnostic.Help}");
        }

        return sb.ToString();
    }

    // Expands tabs to spaces and works out where the caret lands in the expanded
    // line. Without this, tab-indented files put the caret in the wrong place.
    private (string DisplayLine, int CaretStart, int CaretLength) LayOutCaret(
        string rawLine, int lineIndex, TextSpan span)
    {
        var lineStart = source.Text.Length == 0
            ? 0
            : span.Start - (source.GetColumn(span.Start) - 1);

        var startInLine = Math.Clamp(span.Start - lineStart, 0, rawLine.Length);
        var endInLine = Math.Clamp(span.End - lineStart, startInLine, rawLine.Length);

        var display = new StringBuilder();
        var caretStart = 0;
        var caretEnd = 0;

        // Runs one past the last character so a span ending at the line end
        // still gets a caret position.
        for (var i = 0; i <= rawLine.Length; i++)
        {
            if (i == startInLine) caretStart = display.Length;
            if (i == endInLine) caretEnd = display.Length;
            if (i == rawLine.Length) break;

            if (rawLine[i] == '\t')
            {
                var next = ((display.Length / TabWidth) + 1) * TabWidth;
                display.Append(new string(' ', next - display.Length));
            }
            else
            {
                display.Append(rawLine[i]);
            }
        }

        return (display.ToString(), caretStart, Math.Max(1, caretEnd - caretStart));
    }
}
