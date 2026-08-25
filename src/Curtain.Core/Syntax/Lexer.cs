using System.Globalization;
using System.Text;
using Curtain.Core.Diagnostics;
using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// Turns source text into a flat list of tokens. Units are lexical: 13deg and
// 0.05s are single tokens with a normalised value, and #ff4488 is a colour
// literal. Bad input is reported as a diagnostic and lexing continues.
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

    private char Current
    {
        get { return Peek(0); }
    }

    private char Next
    {
        get { return Peek(1); }
    }

    private bool AtEnd
    {
        get { return _position >= source.Length; }
    }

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

    // Returns the next token, or null if trivia was consumed.
    private Token? NextToken()
    {
        SkipWhitespace();

        if (AtEnd)
            return new Token(TokenKind.EndOfFile, new TextSpan(source.Length, 0), string.Empty);

        var start = _position;
        var c = Current;

        if (c == '/' && Next == '/') { SkipLineComment(); return null; }
        if (c == '/' && Next == '*') { SkipBlockComment(); return null; }

        if (char.IsAsciiDigit(c)) return LexNumeric();
        if (c == '#') return LexColor();
        if (c == '"') return LexString();
        if (char.IsLetter(c) || c == '_') return LexIdentifierOrKeyword();

        _position++;

        TokenKind kind;
        var consumedSecond = false;

        switch (c)
        {
            case '+':
                if (Current == '=') { kind = TokenKind.PlusEquals; consumedSecond = true; }
                else kind = TokenKind.Plus;
                break;
            case '-':
                if (Current == '=') { kind = TokenKind.MinusEquals; consumedSecond = true; }
                else kind = TokenKind.Minus;
                break;
            case '*':
                if (Current == '=') { kind = TokenKind.StarEquals; consumedSecond = true; }
                else kind = TokenKind.Star;
                break;
            case '/':
                if (Current == '=') { kind = TokenKind.SlashEquals; consumedSecond = true; }
                else kind = TokenKind.Slash;
                break;
            case '=':
                if (Current == '=') { kind = TokenKind.EqualsEquals; consumedSecond = true; }
                else kind = TokenKind.Equals;
                break;
            case '!':
                if (Current == '=') { kind = TokenKind.BangEquals; consumedSecond = true; }
                else kind = TokenKind.Bang;
                break;
            case '<':
                if (Current == '=') { kind = TokenKind.LessEquals; consumedSecond = true; }
                else kind = TokenKind.Less;
                break;
            case '>':
                if (Current == '=') { kind = TokenKind.GreaterEquals; consumedSecond = true; }
                else kind = TokenKind.Greater;
                break;

            case '&':
                if (Current == '&') { kind = TokenKind.AmpAmp; consumedSecond = true; }
                else kind = TokenKind.Unknown;
                break;
            case '|':
                if (Current == '|') { kind = TokenKind.PipePipe; consumedSecond = true; }
                else kind = TokenKind.Unknown;
                break;

            case '%': kind = TokenKind.Percent; break;
            case '(': kind = TokenKind.LParen; break;
            case ')': kind = TokenKind.RParen; break;
            case '{': kind = TokenKind.LBrace; break;
            case '}': kind = TokenKind.RBrace; break;
            case '[': kind = TokenKind.LBracket; break;
            case ']': kind = TokenKind.RBracket; break;
            case ',': kind = TokenKind.Comma; break;
            case ':': kind = TokenKind.Colon; break;
            case '.': kind = TokenKind.Dot; break;
            case ';': kind = TokenKind.Semicolon; break;

            default: kind = TokenKind.Unknown; break;
        }

        if (consumedSecond) _position++;

        var span = TextSpan.FromBounds(start, _position);

        if (kind == TokenKind.Unknown)
        {
            var help = c == '&' || c == '|'
                ? $"did you mean '{c}{c}'?"
                : "remove it, or put it inside a string literal";

            diagnostics.ReportError(
                "E0001",
                $"unexpected character '{c}'",
                span,
                "this character has no meaning in Curtain",
                help);
        }

        return new Token(kind, span, source.GetText(span));
    }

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

    // Lexes a number and any unit suffix: 120, 0.05s, 250ms, 13deg, 1.57rad.
    // An unknown suffix is reported but still yields a token.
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
        var numberText = source.Text.Substring(start, numberEnd - start);

        // A second '.' means something like 1.2.3.
        if (Current == '.' && char.IsAsciiDigit(Next))
        {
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

        var suffix = source.Text.Substring(suffixStart, _position - suffixStart);
        var span = TextSpan.FromBounds(start, _position);
        var text = source.GetText(span);

        if (!double.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            diagnostics.ReportError("E0006", "malformed number", span,
                "this is not a valid number");
            return new Token(TokenKind.Number, span, text, 0.0);
        }

        switch (suffix)
        {
            case "":
                return new Token(TokenKind.Number, span, text, value);
            case "deg":
                return new Token(TokenKind.Angle, span, text, value);
            case "rad":
                return new Token(TokenKind.Angle, span, text, value * (180.0 / Math.PI));
            case "s":
                return new Token(TokenKind.Duration, span, text, value);
            case "ms":
                return new Token(TokenKind.Duration, span, text, value / 1000.0);
            default:
                return UnknownUnit(suffix, suffixStart, span, text, value);
        }
    }

    private Token UnknownUnit(string suffix, int suffixStart, TextSpan span, string text, double value)
    {
        diagnostics.ReportError(
            "E0003",
            $"unknown unit suffix '{suffix}'",
            TextSpan.FromBounds(suffixStart, suffixStart + suffix.Length),
            $"'{suffix}' is not a known unit",
            "known units are 'deg' and 'rad' for angles, 's' and 'ms' for durations");

        // Recover as a plain number so parsing can carry on.
        return new Token(TokenKind.Number, span, text, value);
    }

    private Token LexColor()
    {
        var start = _position;
        _position++;   // consume '#'

        var digitsStart = _position;
        while (!AtEnd && char.IsAsciiHexDigit(Current)) _position++;

        var digits = source.Text.Substring(digitsStart, _position - digitsStart);

        // If junk follows the hex run, swallow it so the caret covers the whole
        // broken literal rather than pointing at a lone '#'.
        var junkStart = _position;
        while (!AtEnd && char.IsLetterOrDigit(Current)) _position++;
        var junk = source.Text.Substring(junkStart, _position - junkStart);

        var span = TextSpan.FromBounds(start, _position);
        var text = source.GetText(span);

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

    private static byte Hex(string s, int i)
    {
        return Convert.ToByte(s.Substring(i, 2), 16);
    }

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

                var known = true;
                char decoded;

                switch (escape)
                {
                    case 'n': decoded = '\n'; break;
                    case 't': decoded = '\t'; break;
                    case 'r': decoded = '\r'; break;
                    case '\\': decoded = '\\'; break;
                    case '"': decoded = '"'; break;
                    default:
                        decoded = escape;
                        known = false;
                        break;
                }

                sb.Append(decoded);

                if (!known)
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

    private Token LexIdentifierOrKeyword()
    {
        var start = _position;

        while (!AtEnd && (char.IsLetterOrDigit(Current) || Current == '_')) _position++;

        var span = TextSpan.FromBounds(start, _position);
        var text = source.GetText(span);

        if (Keywords.TryGetValue(text, out var keyword)) return new Token(keyword, span, text);
        return new Token(TokenKind.Identifier, span, text);
    }
}
