using System.Text;
using Curtain.Core.Text;

namespace Curtain.Core.Diagnostics;

// Prints a diagnostic as a headline, the source line it came from, a caret
// under the offending characters, and an optional help line.
public class DiagnosticRenderer
{
    private const int TabWidth = 4;

    // ANSI escapes, kept local rather than pulling in a dependency.
    private const string Reset = "\u001b[0m";
    private const string Bold = "\u001b[1m";
    private const string Red = "\u001b[31m";
    private const string Yellow = "\u001b[33m";
    private const string Blue = "\u001b[94m";
    private const string Cyan = "\u001b[36m";

    private SourceText _source;
    private bool _useColor;

    public DiagnosticRenderer(SourceText source)
        : this(source, true)
    {
    }

    public DiagnosticRenderer(SourceText source, bool useColor)
    {
        _source = source;
        _useColor = useColor;
    }

    // Gives back the escape code when colour is on and nothing when it is off,
    // so the same string building works either way.
    private string C(string code)
    {
        if (_useColor)
        {
            return code;
        }

        return string.Empty;
    }

    public string Render(IEnumerable<Diagnostic> diagnostics)
    {
        StringBuilder sb = new StringBuilder();
        List<Diagnostic> list = new List<Diagnostic>();

        foreach (Diagnostic d in diagnostics)
        {
            list.Add(d);
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (i > 0)
            {
                sb.AppendLine();
            }

            sb.Append(Render(list[i]));
        }

        return sb.ToString();
    }

    public string Render(Diagnostic diagnostic)
    {
        StringBuilder sb = new StringBuilder();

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

        int lineIndex = _source.GetLineIndex(diagnostic.Span.Start);
        int lineNumber = lineIndex + 1;
        int column = _source.GetColumn(diagnostic.Span.Start);
        int gutterWidth = lineNumber.ToString().Length;
        string pad = new string(' ', gutterWidth);

        sb.Append(C(Bold) + C(severityColor) + severityText + "[" + diagnostic.Code + "]" + C(Reset));
        sb.AppendLine(C(Bold) + ": " + diagnostic.Message + C(Reset));

        sb.AppendLine(pad + C(Blue) + " ┌─" + C(Reset) + " "
            + _source.FileName + ":" + lineNumber + ":" + column);
        sb.AppendLine(pad + C(Blue) + " │" + C(Reset));

        string rawLine = _source.GetLineText(lineIndex);

        string displayLine;
        int caretStart;
        int caretLength;

        LayOutCaret(rawLine, diagnostic.Span, out displayLine, out caretStart, out caretLength);

        sb.AppendLine(C(Blue) + lineNumber + " │" + C(Reset) + " " + displayLine);

        string carets = new string('^', Math.Max(1, caretLength));
        string caretLine = new string(' ', caretStart) + carets;

        string label;

        if (diagnostic.Label == null)
        {
            label = string.Empty;
        }
        else
        {
            label = " " + diagnostic.Label;
        }

        sb.AppendLine(pad + C(Blue) + " │" + C(Reset) + " "
            + C(severityColor) + caretLine + label + C(Reset));

        if (diagnostic.Help != null)
        {
            sb.AppendLine(pad + C(Blue) + " │" + C(Reset));
            sb.AppendLine(pad + C(Blue) + " =" + C(Reset) + " "
                + C(Bold) + C(Cyan) + "help" + C(Reset) + ": " + diagnostic.Help);
        }

        return sb.ToString();
    }

    // Expands tabs to spaces and works out where the caret lands in the expanded
    // line. Without this, tab-indented files put the caret in the wrong place.
    private void LayOutCaret(string rawLine, TextSpan span,
        out string displayLine, out int caretStart, out int caretLength)
    {
        int lineStart;

        if (_source.Text.Length == 0)
        {
            lineStart = 0;
        }
        else
        {
            lineStart = span.Start - (_source.GetColumn(span.Start) - 1);
        }

        int startInLine = Clamp(span.Start - lineStart, 0, rawLine.Length);
        int endInLine = Clamp(span.End - lineStart, startInLine, rawLine.Length);

        StringBuilder display = new StringBuilder();
        int start = 0;
        int end = 0;

        // Runs one past the last character so a span ending at the line end
        // still gets a caret position.
        for (int i = 0; i <= rawLine.Length; i++)
        {
            if (i == startInLine)
            {
                start = display.Length;
            }

            if (i == endInLine)
            {
                end = display.Length;
            }

            if (i == rawLine.Length)
            {
                break;
            }

            if (rawLine[i] == '\t')
            {
                int next = ((display.Length / TabWidth) + 1) * TabWidth;
                display.Append(new string(' ', next - display.Length));
            }
            else
            {
                display.Append(rawLine[i]);
            }
        }

        displayLine = display.ToString();
        caretStart = start;
        caretLength = Math.Max(1, end - start);
    }

    // Math.Clamp does this, but spelling it out keeps the rule in one place.
    private static int Clamp(int value, int low, int high)
    {
        if (value < low)
        {
            return low;
        }

        if (value > high)
        {
            return high;
        }

        return value;
    }
}
