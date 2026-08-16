using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

/// <summary>
/// A single lexical unit.
///
/// <see cref="Value"/> holds the decoded payload for literals, so the parser
/// never re-parses text:
///   Number   -> double
///   Angle    -> double, always normalised to DEGREES
///   Duration -> double, always normalised to SECONDS
///   Color    -> <see cref="ColorValue"/>
///   String   -> string, with escapes already resolved
///
/// Normalising units here means the rest of the compiler never has to ask
/// "was that radians or degrees?" — a whole category of bug, deleted at the
/// lexer boundary.
/// </summary>
public sealed record Token(TokenKind Kind, TextSpan Span, string Text, object? Value = null)
{
    public double AsNumber => Value is double d
        ? d
        : throw new InvalidOperationException($"{Kind} token has no numeric value.");

    public string AsString => Value as string
        ?? throw new InvalidOperationException($"{Kind} token has no string value.");

    public ColorValue AsColor => Value is ColorValue c
        ? c
        : throw new InvalidOperationException($"{Kind} token has no colour value.");

    public bool Is(TokenKind kind) => Kind == kind;

    public override string ToString() => $"{Kind} '{Text}' {Span}";
}

/// <summary>An RGBA colour, as written by a <c>#rrggbb</c> or <c>#rrggbbaa</c> literal.</summary>
public readonly record struct ColorValue(byte R, byte G, byte B, byte A = 255)
{
    public override string ToString() =>
        A == 255 ? $"#{R:x2}{G:x2}{B:x2}" : $"#{R:x2}{G:x2}{B:x2}{A:x2}";
}
