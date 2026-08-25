namespace Curtain.Core.Text;

// A source file plus a precomputed list of line start offsets, so a character
// offset can be turned into a line/column pair without rescanning the file.
public sealed class SourceText
{
    private readonly int[] _lineStarts;

    public string FileName { get; }
    public string Text { get; }

    public int Length
    {
        get { return Text.Length; }
    }

    public int LineCount
    {
        get { return _lineStarts.Length; }
    }

    public SourceText(string text, string fileName = "<input>")
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        FileName = fileName;
        _lineStarts = ComputeLineStarts(text);
    }

    public char this[int index]
    {
        get { return Text[index]; }
    }

    private static int[] ComputeLineStarts(string text)
    {
        var starts = new List<int> { 0 };

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            starts.Add(i + 1);
        }

        return starts.ToArray();
    }

    // Zero-based line index containing the position.
    public int GetLineIndex(int position)
    {
        if (position < 0) return 0;
        if (position >= Length) return _lineStarts.Length - 1;

        // Binary search: find the last line start that is <= position.
        var index = Array.BinarySearch(_lineStarts, position);
        return index >= 0 ? index : ~index - 1;
    }

    // One-based line number.
    public int GetLineNumber(int position)
    {
        return GetLineIndex(position) + 1;
    }

    // One-based column number.
    public int GetColumn(int position)
    {
        return position - _lineStarts[GetLineIndex(position)] + 1;
    }

    // The text of a line, without its trailing newline.
    public string GetLineText(int lineIndex)
    {
        if (lineIndex < 0 || lineIndex >= _lineStarts.Length) return string.Empty;

        var start = _lineStarts[lineIndex];
        var end = lineIndex + 1 < _lineStarts.Length ? _lineStarts[lineIndex + 1] : Length;

        // Trim the line break characters.
        while (end > start && (Text[end - 1] == '\n' || Text[end - 1] == '\r')) end--;

        return Text.Substring(start, end - start);
    }

    public string GetText(TextSpan span)
    {
        var start = Math.Clamp(span.Start, 0, Length);
        var end = Math.Clamp(span.End, 0, Length);
        return Text.Substring(start, end - start);
    }

    public static SourceText FromFile(string path)
    {
        return new SourceText(File.ReadAllText(path), path);
    }
}
