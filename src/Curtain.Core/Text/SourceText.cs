namespace Curtain.Core.Text;

/// <summary>
/// A source file plus a precomputed line index, so we can turn a character
/// offset into a human line/column pair without rescanning the file.
///
/// The lexer works purely in offsets (fast, simple). Only the diagnostic
/// renderer needs line/column, and only for the handful of spans it prints.
/// </summary>
public sealed class SourceText
{
    private readonly int[] _lineStarts;

    public string FileName { get; }
    public string Text { get; }
    public int Length => Text.Length;
    public int LineCount => _lineStarts.Length;

    public SourceText(string text, string fileName = "<input>")
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        FileName = fileName;
        _lineStarts = ComputeLineStarts(text);
    }

    public char this[int index] => Text[index];

    private static int[] ComputeLineStarts(string text)
    {
        var starts = new List<int> { 0 };

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            starts.Add(i + 1);
        }

        return [.. starts];
    }

    /// <summary>Zero-based line index containing <paramref name="position"/>.</summary>
    public int GetLineIndex(int position)
    {
        if (position < 0) return 0;
        if (position >= Length) return _lineStarts.Length - 1;

        // Binary search: find the last line start that is <= position.
        var index = Array.BinarySearch(_lineStarts, position);
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>One-based line number, as a human would say it.</summary>
    public int GetLineNumber(int position) => GetLineIndex(position) + 1;

    /// <summary>One-based column number, as a human would say it.</summary>
    public int GetColumn(int position) => position - _lineStarts[GetLineIndex(position)] + 1;

    /// <summary>The text of a line, without its trailing newline.</summary>
    public string GetLineText(int lineIndex)
    {
        if (lineIndex < 0 || lineIndex >= _lineStarts.Length) return string.Empty;

        var start = _lineStarts[lineIndex];
        var end = lineIndex + 1 < _lineStarts.Length ? _lineStarts[lineIndex + 1] : Length;

        // Trim the line break characters.
        while (end > start && (Text[end - 1] == '\n' || Text[end - 1] == '\r')) end--;

        return Text[start..end];
    }

    public string GetText(TextSpan span) =>
        Text[Math.Clamp(span.Start, 0, Length)..Math.Clamp(span.End, 0, Length)];

    public static SourceText FromFile(string path) =>
        new(File.ReadAllText(path), path);
}
