using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// A single lexical unit. Value holds the decoded payload for literals, so the
// parser never re-parses text. Angles are stored in degrees and durations in
// seconds, whatever unit was written.
public class Token
{
    public TokenKind Kind;
    public TextSpan Span;
    public string Text;

    // The decoded literal: a double, a string or a ColorValue. Null for
    // tokens that do not carry one, such as '{' or a keyword.
    public object? Value;

    public Token(TokenKind kind, TextSpan span, string text)
        : this(kind, span, text, null)
    {
    }

    public Token(TokenKind kind, TextSpan span, string text, object? value)
    {
        Kind = kind;
        Span = span;
        Text = text;
        Value = value;
    }

    public double AsNumber
    {
        get
        {
            if (Value is double)
            {
                return (double)Value;
            }

            throw new InvalidOperationException(Kind + " token has no numeric value.");
        }
    }

    public string AsString
    {
        get
        {
            if (Value is string)
            {
                return (string)Value;
            }

            throw new InvalidOperationException(Kind + " token has no string value.");
        }
    }

    public ColorValue AsColor
    {
        get
        {
            if (Value is ColorValue)
            {
                return (ColorValue)Value;
            }

            throw new InvalidOperationException(Kind + " token has no colour value.");
        }
    }

    public bool Is(TokenKind kind)
    {
        return Kind == kind;
    }

    public override string ToString()
    {
        return Kind + " '" + Text + "' " + Span;
    }
}

// An RGBA colour, written as #rrggbb or #rrggbbaa.
public struct ColorValue
{
    public byte R;
    public byte G;
    public byte B;
    public byte A;

    public ColorValue(byte r, byte g, byte b)
        : this(r, g, b, 255)
    {
    }

    public ColorValue(byte r, byte g, byte b, byte a)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public override string ToString()
    {
        string rgb = R.ToString("x2") + G.ToString("x2") + B.ToString("x2");

        if (A == 255)
        {
            return "#" + rgb;
        }

        return "#" + rgb + A.ToString("x2");
    }
}
