namespace Curtain.Core.Text;

/// <summary>
/// A half-open range of characters in a source file: [Start, Start + Length).
///
/// Every token, every AST node and every diagnostic carries one of these.
/// Adding spans later is miserable, so they go in from the very first commit.
/// </summary>
public readonly record struct TextSpan(int Start, int Length)
{
    public int End => Start + Length;

    public static TextSpan FromBounds(int start, int end) => new(start, end - start);

    /// <summary>Smallest span covering both operands. Used to give a parent AST node
    /// the full extent of its children.</summary>
    public static TextSpan Cover(TextSpan a, TextSpan b) =>
        FromBounds(Math.Min(a.Start, b.Start), Math.Max(a.End, b.End));

    public bool Contains(int position) => position >= Start && position < End;

    public override string ToString() => $"[{Start}..{End})";
}
