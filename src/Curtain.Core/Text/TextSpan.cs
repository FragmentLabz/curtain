namespace Curtain.Core.Text;

// A half-open range of characters in a source file: [Start, Start + Length).
// Tokens, AST nodes and diagnostics all carry one.
public struct TextSpan
{
    public int Start;
    public int Length;

    public TextSpan(int start, int length)
    {
        Start = start;
        Length = length;
    }

    public int End
    {
        get { return Start + Length; }
    }

    public static TextSpan FromBounds(int start, int end)
    {
        return new TextSpan(start, end - start);
    }

    // Smallest span covering both operands.
    public static TextSpan Cover(TextSpan a, TextSpan b)
    {
        int start = Math.Min(a.Start, b.Start);
        int end = Math.Max(a.End, b.End);

        return FromBounds(start, end);
    }

    public bool Contains(int position)
    {
        return position >= Start && position < End;
    }

    public override string ToString()
    {
        return "[" + Start + ".." + End + ")";
    }
}
