using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// A single lexical unit. Value holds the decoded payload for literals, so the
// parser never re-parses text. Angles are stored in degrees and durations in
// seconds, whatever unit was written.
public sealed record Token(TokenKind Kind, TextSpan Span, string Text, object? Value = null)
{
    public double AsNumber
    {
        get
        {
            if (Value is double d) return d;
            throw new InvalidOperationException($"{Kind} token has no numeric value.");
        }
    }

    public string AsString
    {
        get
        {
            if (Value is string s) return s;
            throw new InvalidOperationException($"{Kind} token has no string value.");
        }
    }

    public ColorValue AsColor
    {
        get
        {
            if (Value is ColorValue c) return c;
            throw new InvalidOperationException($"{Kind} token has no colour value.");
        }
    }

    public bool Is(TokenKind kind)
    {
        return Kind == kind;
    }

    public override string ToString()
    {
        return $"{Kind} '{Text}' {Span}";
    }
}

// An RGBA colour, written as #rrggbb or #rrggbbaa.
public readonly record struct ColorValue(byte R, byte G, byte B, byte A = 255)
{
    public override string ToString()
    {
        if (A == 255) return $"#{R:x2}{G:x2}{B:x2}";
        return $"#{R:x2}{G:x2}{B:x2}{A:x2}";
    }
}
