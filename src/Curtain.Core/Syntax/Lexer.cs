using System.Globalization;
using System.Text;
using Curtain.Core.Diagnostics;
using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

/// <summary>
/// Turns source text into a flat list of tokens.
///
/// Two things here are worth noticing, because they are the reason this is a
/// domain-specific language rather than a general-purpose one wearing a hat:
///
///   1. Units are lexical. <c>13deg</c> and <c>0.05s</c> are single tokens with
///      a normalised value, not a number followed by an identifier. The domain's
///      quantities are built into the grammar at the lowest possible level.
///
///   2. Colours are literals. <c>#ff4488</c> is a first-class token, because in
///      this domain you write colours constantly.
///
/// The lexer never throws on bad input. It reports a diagnostic, produces a
/// best-guess token, and keeps going — so one typo does not hide the next five.
/// </summary>
public sealed class Lexer(SourceText source, DiagnosticBag diagnostics)
{
    private static readonly Dictionary<string, TokenKind> Keywords = new(StringComparer.Ordinal)
    {
        ["pattern"] = TokenKind.Pattern,
        ["bullet"] = TokenKind.Bullet,
        ["var"] = TokenKind.Var,
        ["repeat"] = TokenKind.Repeat,
        ["wait"] = TokenKind.Wait,
        ["fire"] = TokenKind.Fire,
        ["spread"] = TokenKind.Spread,
        ["over"] = TokenKind.Over,
        ["from"] = TokenKind.From,
        ["parallel"] = TokenKind.Parallel,
        ["on"] = TokenKind.On,
        ["spawn"] = TokenKind.Spawn,
        ["despawn"] = TokenKind.Despawn,
        ["turn"] = TokenKind.Turn,
        ["toward"] = TokenKind.Toward,
        ["if"] = TokenKind.If,
        ["else"] = TokenKind.Else,
        ["it"] = TokenKind.It,
        ["player"] = TokenKind.Player,
        ["true"] = TokenKind.True,
        ["false"] = TokenKind.False,
    };

    private int _position;

    private char Current => Peek(0);
    private char Next => Peek(1);
    private bool AtEnd => _position >= source.Length;

    private char Peek(int offset)
    {
        var index = _position + offset;
        return index < source.Length ? source[index] : '\0';
    }

    public List<Token> Tokenize()
    {
        var tokens = new List<Token>();

        while (true)
        {
            var token = NextToken();
            if (token is null) continue;      // trivia: whitespace or comment

            tokens.Add(token);
            if (token.Kind == TokenKind.EndOfFile) break;
        }

        return tokens;
    }

    /// <summary>Returns the next token, or null if trivia was consumed.</summary>
    private Token? NextToken()
    {
        SkipWhitespace();

        if (AtEnd)
            return new Token(TokenKind.EndOfFile, new TextSpan(source.Length, 0), string.Empty);

        var start = _position;
        var c = Current;

        // ── comments ────────────────────────────────────────────────────────
        if (c == '/' && Next == '/') { SkipLineComment(); return null; }
        if (c == '/' && Next == '*') { SkipBlockComment(); return null; }

        // ── literals ────────────────────────────────────────────────────────
        if (char.IsAsciiDigit(c)) return LexNumeric();
        if (c == '#') return LexColor();
        if (c == '"') return LexString();
        if (char.IsLetter(c) || c == '_') return LexIdentifierOrKeyword();

        // ── operators and punctuation ───────────────────────────────────────
        _position++;

        var (kind, consumedSecond) = c switch
        {
            '+' when Current == '=' => (TokenKind.PlusEquals, true),
            '-' when Current == '=' => (TokenKind.MinusEquals, true),
            '*' when Current == '=' => (TokenKind.StarEquals, true),
            '/' when Current == '=' => (TokenKind.SlashEquals, true),
            '=' when Current == '=' => (TokenKind.EqualsEquals, true),
            '!' when Current == '=' => (TokenKind.BangEquals, true),
            '<' when Current == '=' => (TokenKind.LessEquals, true),
            '>' when Current == '=' => (TokenKind.GreaterEquals, true),
            '&' when Current == '&' => (TokenKind.AmpAmp, true),
            '|' when Current == '|' => (TokenKind.PipePipe, true),

            '+' => (TokenKind.Plus, false),
            '-' => (TokenKind.Minus, false),
            '*' => (TokenKind.Star, false),
            '/' => (TokenKind.Slash, false),
            '%' => (TokenKind.Percent, false),
            '=' => (TokenKind.Equals, false),
            '!' => (TokenKind.Bang, false),
            '<' => (TokenKind.Less, false),
            '>' => (TokenKind.Greater, false),
            '(' => (TokenKind.LParen, false),
            ')' => (TokenKind.RParen, false),
            '{' => (TokenKind.LBrace, false),
            '}' => (TokenKind.RBrace, false),
            '[' => (TokenKind.LBracket, false),
            ']' => (TokenKind.RBracket, false),
            ',' => (TokenKind.Comma, false),
            ':' => (TokenKind.Colon, false),
            '.' => (TokenKind.Dot, false),
            ';' => (TokenKind.Semicolon, false),

            _ => (TokenKind.Unknown, false)
        };

        if (consumedSecond) _position++;

        var span = TextSpan.FromBounds(start, _position);

        if (kind == TokenKind.Unknown)
        {
            diagnostics.ReportError(
                "E0001",
                $"unexpected character '{c}'",
                span,
                "this character has no meaning in Curtain",
                c is '&' or '|'
                    ? $"did you mean '{c}{c}'?"
                    : "remove it, or put it inside a string literal");
        }

        return new Token(kind, span, source.GetText(span));
    }

    // ── trivia ──────────────────────────────────────────────────────────────

    private void SkipWhitespace()
    {
        while (!AtEnd && char.IsWhiteSpace(Current)) _position++;
    }

    private void SkipLineComment()
    {
        while (!AtEnd && Current != '\n') _position++;
    }

    private void SkipBlockComment()
    {
        var start = _position;
        _position += 2;   // consume the opening /*

        while (true)
        {
            if (AtEnd)
            {
                diagnostics.ReportError(
                    "E0005",
                    "unterminated block comment",
                    new TextSpan(start, 2),
                    "this comment is never closed",
                    "add '*/' to close it");
                return;
            }

            if (Current == '*' && Next == '/') { _position += 2; return; }
            _position++;
        }
    }

    // ── numeric literals, with units ────────────────────────────────────────

    /// <summary>
    /// Lexes a number and any unit suffix attached to it.
    ///
    ///   120      -> Number
    ///   0.05s    -> Duration (0.05 seconds)
    ///   250ms    -> Duration (0.25 seconds)
    ///   13deg    -> Angle    (13 degrees)
    ///   1.57rad  -> Angle    (~89.95 degrees)
    ///   13rad2   -> error E0003, and we still return an Angle so parsing continues
    /// </summary>
    private Token LexNumeric()
    {
        var start = _position;

        while (!AtEnd && char.IsAsciiDigit(Current)) _position++;

        // A '.' is only part of the number if a digit follows it, so that
        // `player.x` and `1.5` both lex correctly.
        if (Current == '.' && char.IsAsciiDigit(Next))
        {
            _position++;
            while (!AtEnd && char.IsAsciiDigit(Current)) _position++;
        }

        var numberEnd = _position;
        var numberText = source.Text[start..numberEnd];

        // A second '.' means something like 1.2.3 — catch it here with a clear message.
        if (Current == '.' && char.IsAsciiDigit(Next))
        {
            var badStart = _position;
            _position++;
            while (!AtEnd && char.IsAsciiDigit(Current)) _position++;

            diagnostics.ReportError(
                "E0006",
                "malformed number",
                TextSpan.FromBounds(start, _position),
                "a number cannot contain two decimal points",
                $"did you mean '{numberText}'?");
        }

        // Unit suffix: any run of letters immediately after the digits.
        var suffixStart = _position;
        while (!AtEnd && char.IsLetter(Current)) _position++;

        var suffix = source.Text[suffixStart.._position];
        var span = TextSpan.FromBounds(start, _position);
        var text = source.GetText(span);

        if (!double.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            diagnostics.ReportError("E0006", "malformed number", span,
                "this is not a valid number");
            return new Token(TokenKind.Number, span, text, 0.0);
        }

        return suffix switch
        {
            "" => new Token(TokenKind.Number, span, text, value),
            "deg" => new Token(TokenKind.Angle, span, text, value),
            "rad" => new Token(TokenKind.Angle, span, text, value * (180.0 / Math.PI)),
            "s" => new Token(TokenKind.Duration, span, text, value),
            "ms" => new Token(TokenKind.Duration, span, text, value / 1000.0),
            _ => UnknownUnit(suffix, suffixStart, span, text, value)
        };
    }

    private Token UnknownUnit(string suffix, int suffixStart, TextSpan span, string text, double value)
    {
        diagnostics.ReportError(
            "E0003",
            $"unknown unit suffix '{suffix}'",
            TextSpan.FromBounds(suffixStart, suffixStart + suffix.Length),
            $"'{suffix}' is not a known unit",
            "known units are 'deg' and 'rad' for angles, 's' and 'ms' for durations");

        // Recover as a plain number so the parser can carry on and find more errors.
        return new Token(TokenKind.Number, span, text, value);
    }

    // ── colour literals ─────────────────────────────────────────────────────

    private Token LexColor()
    {
        var start = _position;
        _position++;   // consume '#'

        var digitsStart = _position;
        while (!AtEnd && char.IsAsciiHexDigit(Current)) _position++;

        var digits = source.Text[digitsStart.._position];

        // If junk follows the hex run, swallow it so the caret covers the whole
        // broken literal rather than pointing at a lone '#'.
        var junkStart = _position;
        while (!AtEnd && char.IsLetterOrDigit(Current)) _position++;
        var junk = source.Text[junkStart.._position];

        var span = TextSpan.FromBounds(start, _position);
        var text = source.GetText(span);

        static byte Hex(string s, int i) => Convert.ToByte(s.Substring(i, 2), 16);

        if (junk.Length > 0)
        {
            diagnostics.ReportError(
                "E0004",
                "malformed colour literal",
                span,
                $"'{junk[0]}' is not a hex digit",
                "colours are written with the digits 0-9 and a-f, as in '#ff4488'");

            return new Token(TokenKind.Color, span, text, new ColorValue(255, 255, 255));
        }

        switch (digits.Length)
        {
            // #rgb shorthand -> #rrggbb
            case 3:
            {
                var r = Convert.ToByte($"{digits[0]}{digits[0]}", 16);
                var g = Convert.ToByte($"{digits[1]}{digits[1]}", 16);
                var b = Convert.ToByte($"{digits[2]}{digits[2]}", 16);
                return new Token(TokenKind.Color, span, text, new ColorValue(r, g, b));
            }
            case 6:
                return new Token(TokenKind.Color, span, text,
                    new ColorValue(Hex(digits, 0), Hex(digits, 2), Hex(digits, 4)));
            case 8:
                return new Token(TokenKind.Color, span, text,
                    new ColorValue(Hex(digits, 0), Hex(digits, 2), Hex(digits, 4), Hex(digits, 6)));
            default:
                diagnostics.ReportError(
                    "E0004",
                    "malformed colour literal",
                    span,
                    $"expected 3, 6 or 8 hex digits, found {digits.Length}",
                    "colours look like '#f48', '#ff4488' or '#ff4488cc'");

                return new Token(TokenKind.Color, span, text, new ColorValue(255, 255, 255));
        }
    }

    // ── string literals ─────────────────────────────────────────────────────

    private Token LexString()
    {
        var start = _position;
        _position++;   // consume the opening quote

        var sb = new StringBuilder();

        while (true)
        {
            if (AtEnd || Current == '\n')
            {
                var span = TextSpan.FromBounds(start, _position);
                diagnostics.ReportError(
                    "E0002",
                    "unterminated string",
                    span,
                    "this string is never closed",
                    "add a closing '\"' before the end of the line");

                return new Token(TokenKind.String, span, source.GetText(span), sb.ToString());
            }

            if (Current == '"')
            {
                _position++;
                var span = TextSpan.FromBounds(start, _position);
                return new Token(TokenKind.String, span, source.GetText(span), sb.ToString());
            }

            if (Current == '\\')
            {
                _position++;
                var escape = Current;
                _position++;

                sb.Append(escape switch
                {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    '\\' => '\\',
                    '"' => '"',
                    _ => escape
                });

                if (escape is not ('n' or 't' or 'r' or '\\' or '"'))
                {
                    diagnostics.ReportWarning(
                        "W0001",
                        $"unknown escape sequence '\\{escape}'",
                        new TextSpan(_position - 2, 2),
                        "this backslash has no effect",
                        @"valid escapes are \n, \t, \r, \\ and \""");
                }

                continue;
            }

            sb.Append(Current);
            _position++;
        }
    }

    // ── identifiers and keywords ────────────────────────────────────────────

    private Token LexIdentifierOrKeyword()
    {
        var start = _position;

        while (!AtEnd && (char.IsLetterOrDigit(Current) || Current == '_')) _position++;

        var span = TextSpan.FromBounds(start, _position);
        var text = source.GetText(span);

        return Keywords.TryGetValue(text, out var keyword)
            ? new Token(keyword, span, text)
            : new Token(TokenKind.Identifier, span, text);
    }
}
