namespace Curtain.Core.Text;

// A source file plus a precomputed list of line start offsets, so a character
// offset can be turned into a line/column pair without rescanning the file.
public class SourceText
{
    private int[] _lineStarts;

    private string _fileName;
    private string _text;

    public string FileName
    {
        get { return _fileName; }
    }

    public string Text
    {
        get { return _text; }
    }

    public int Length
    {
        get { return _text.Length; }
    }

    public int LineCount
    {
        get { return _lineStarts.Length; }
    }

    public SourceText(string text)
        : this(text, "<input>")
    {
    }

    public SourceText(string text, string fileName)
    {
        if (text == null)
        {
            throw new ArgumentNullException("text");
        }

        _text = text;
        _fileName = fileName;
        _lineStarts = ComputeLineStarts(text);
    }

    public char this[int index]
    {
        get { return _text[index]; }
    }

    private static int[] ComputeLineStarts(string text)
    {
        List<int> starts = new List<int>();
        starts.Add(0);

        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return starts.ToArray();
    }

    // Zero-based line index containing the position.
    public int GetLineIndex(int position)
    {
        if (position < 0)
        {
            return 0;
        }

        if (position >= Length)
        {
            return _lineStarts.Length - 1;
        }

        // Walk the line starts until the next one is past the position. The
        // last one that is not past it is the line we are on.
        int line = 0;

        for (int i = 0; i < _lineStarts.Length; i++)
        {
            if (_lineStarts[i] <= position)
            {
                line = i;
            }
            else
            {
                break;
            }
        }

        return line;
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
        if (lineIndex < 0 || lineIndex >= _lineStarts.Length)
        {
            return string.Empty;
        }

        int start = _lineStarts[lineIndex];
        int end;

        if (lineIndex + 1 < _lineStarts.Length)
        {
            end = _lineStarts[lineIndex + 1];
        }
        else
        {
            end = Length;
        }

        // Trim the line break characters.
        while (end > start && (_text[end - 1] == '\n' || _text[end - 1] == '\r'))
        {
            end = end - 1;
        }

        return _text.Substring(start, end - start);
    }

    public string GetText(TextSpan span)
    {
        int start = span.Start;
        int end = span.End;

        if (start < 0)
        {
            start = 0;
        }

        if (start > Length)
        {
            start = Length;
        }

        if (end < 0)
        {
            end = 0;
        }

        if (end > Length)
        {
            end = Length;
        }

        return _text.Substring(start, end - start);
    }

    public static SourceText FromFile(string path)
    {
        return new SourceText(File.ReadAllText(path), path);
    }
}
