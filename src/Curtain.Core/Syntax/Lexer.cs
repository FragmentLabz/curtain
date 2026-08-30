using System.Globalization;
using System.Text;
using Curtain.Core.Diagnostics;
using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// Turns source text into a flat list of tokens. Units are lexical: 13deg and
// 0.05s are single tokens with a normalised value, and #ff4488 is a colour
// literal. Bad input is reported as a diagnostic and lexing continues.
public class Lexer
{
    private static Dictionary<string, TokenKind> Keywords = BuildKeywords();

    private static Dictionary<string, TokenKind> BuildKeywords()
    {
        Dictionary<string, TokenKind> table = new Dictionary<string, TokenKind>();

        table.Add("pattern", TokenKind.Pattern);
        table.Add("bullet", TokenKind.Bullet);
        table.Add("var", TokenKind.Var);
        table.Add("repeat", TokenKind.Repeat);
        table.Add("wait", TokenKind.Wait);
        table.Add("fire", TokenKind.Fire);
        table.Add("spread", TokenKind.Spread);
        table.Add("over", TokenKind.Over);
        table.Add("from", TokenKind.From);
        table.Add("parallel", TokenKind.Parallel);
        table.Add("on", TokenKind.On);
        table.Add("spawn", TokenKind.Spawn);
        table.Add("despawn", TokenKind.Despawn);
        table.Add("turn", TokenKind.Turn);
        table.Add("toward", TokenKind.Toward);
        table.Add("if", TokenKind.If);
        table.Add("else", TokenKind.Else);
        table.Add("it", TokenKind.It);
        table.Add("player", TokenKind.Player);
        table.Add("true", TokenKind.True);
        table.Add("false", TokenKind.False);

        return table;
    }

    private SourceText _source;
    private DiagnosticBag _diagnostics;

    private int _position;

    public Lexer(SourceText source, DiagnosticBag diagnostics)
    {
        _source = source;
        _diagnostics = diagnostics;
        _position = 0;
    }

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
        get { return _position >= _source.Length; }
    }

    private char Peek(int offset)
    {
        int index = _position + offset;

        if (index < _source.Length)
        {
            return _source[index];
        }

        return '\0';
    }

    // The character tests, spelled out so there is no doubt about what counts.
    private static bool IsDigit(char c)
    {
        return c >= '0' && c <= '9';
    }

    private static bool IsHexDigit(char c)
    {
        if (IsDigit(c))
        {
            return true;
        }

        if (c >= 'a' && c <= 'f')
        {
            return true;
        }

        if (c >= 'A' && c <= 'F')
        {
            return true;
        }

        return false;
    }

    public List<Token> Tokenize()
    {
        List<Token> tokens = new List<Token>();

        while (true)
        {
            Token? token = NextToken();

            // Null means we ate whitespace or a comment, so go round again.
            if (token == null)
            {
                continue;
            }

            tokens.Add(token);

            if (token.Kind == TokenKind.EndOfFile)
            {
                break;
            }
        }

        return tokens;
    }

    // Returns the next token, or null if trivia was consumed.
    private Token? NextToken()
    {
        SkipWhitespace();

        if (AtEnd)
        {
            return new Token(TokenKind.EndOfFile, new TextSpan(_source.Length, 0), string.Empty);
        }

        int start = _position;
        char c = Current;

        if (c == '/' && Next == '/')
        {
            SkipLineComment();
            return null;
        }

        if (c == '/' && Next == '*')
        {
            SkipBlockComment();
            return null;
        }

        if (IsDigit(c))
        {
            return LexNumeric();
        }

        if (c == '#')
        {
            return LexColor();
        }

        if (c == '"')
        {
            return LexString();
        }

        if (char.IsLetter(c) || c == '_')
        {
            return LexIdentifierOrKeyword();
        }

        _position = _position + 1;

        TokenKind kind;

        // True when the operator is two characters long, like '+=' or '&&'.
        bool consumedSecond = false;

        switch (c)
        {
            case '+':
                if (Current == '=')
                {
                    kind = TokenKind.PlusEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Plus;
                }
                break;
            case '-':
                if (Current == '=')
                {
                    kind = TokenKind.MinusEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Minus;
                }
                break;
            case '*':
                if (Current == '=')
                {
                    kind = TokenKind.StarEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Star;
                }
                break;
            case '/':
                if (Current == '=')
                {
                    kind = TokenKind.SlashEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Slash;
                }
                break;
            case '=':
                if (Current == '=')
                {
                    kind = TokenKind.EqualsEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Equals;
                }
                break;
            case '!':
                if (Current == '=')
                {
                    kind = TokenKind.BangEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Bang;
                }
                break;
            case '<':
                if (Current == '=')
                {
                    kind = TokenKind.LessEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Less;
                }
                break;
            case '>':
                if (Current == '=')
                {
                    kind = TokenKind.GreaterEquals;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Greater;
                }
                break;

            // A single '&' or '|' is not an operator in Curtain.
            case '&':
                if (Current == '&')
                {
                    kind = TokenKind.AmpAmp;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Unknown;
                }
                break;
            case '|':
                if (Current == '|')
                {
                    kind = TokenKind.PipePipe;
                    consumedSecond = true;
                }
                else
                {
                    kind = TokenKind.Unknown;
                }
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

        if (consumedSecond)
        {
            _position = _position + 1;
        }

        TextSpan span = TextSpan.FromBounds(start, _position);

        if (kind == TokenKind.Unknown)
        {
            string help;

            if (c == '&' || c == '|')
            {
                help = $"did you mean '{c}{c}'?";
            }
            else
            {
                help = "remove it, or put it inside a string literal";
            }

            _diagnostics.ReportError(
                "E0001",
                $"unexpected character '{c}'",
                span,
                "this character has no meaning in Curtain",
                help);
        }

        return new Token(kind, span, _source.GetText(span));
    }

    private void SkipWhitespace()
    {
        while (!AtEnd && char.IsWhiteSpace(Current))
        {
            _position = _position + 1;
        }
    }

    private void SkipLineComment()
    {
        while (!AtEnd && Current != '\n')
        {
            _position = _position + 1;
        }
    }

    private void SkipBlockComment()
    {
        int start = _position;
        _position = _position + 2;   // consume the opening /*

        while (true)
        {
            if (AtEnd)
            {
                _diagnostics.ReportError(
                    "E0005",
                    "unterminated block comment",
                    new TextSpan(start, 2),
                    "this comment is never closed",
                    "add '*/' to close it");
                return;
            }

            if (Current == '*' && Next == '/')
            {
                _position = _position + 2;
                return;
            }

            _position = _position + 1;
        }
    }

    // Lexes a number and any unit suffix: 120, 0.05s, 250ms, 13deg, 1.57rad.
    // An unknown suffix is reported but still yields a token.
    private Token LexNumeric()
    {
        int start = _position;

        while (!AtEnd && IsDigit(Current))
        {
            _position = _position + 1;
        }

        // A '.' is only part of the number if a digit follows it, so that
        // `player.x` and `1.5` both lex correctly.
        if (Current == '.' && IsDigit(Next))
        {
            _position = _position + 1;

            while (!AtEnd && IsDigit(Current))
            {
                _position = _position + 1;
            }
        }

        int numberEnd = _position;
        string numberText = _source.Text.Substring(start, numberEnd - start);

        // A second '.' means something like 1.2.3.
        if (Current == '.' && IsDigit(Next))
        {
            _position = _position + 1;

            while (!AtEnd && IsDigit(Current))
            {
                _position = _position + 1;
            }

            _diagnostics.ReportError(
                "E0006",
                "malformed number",
                TextSpan.FromBounds(start, _position),
                "a number cannot contain two decimal points",
                $"did you mean '{numberText}'?");
        }

        // Unit suffix: any run of letters immediately after the digits.
        int suffixStart = _position;

        while (!AtEnd && char.IsLetter(Current))
        {
            _position = _position + 1;
        }

        string suffix = _source.Text.Substring(suffixStart, _position - suffixStart);
        TextSpan span = TextSpan.FromBounds(start, _position);
        string text = _source.GetText(span);

        double value;
        bool parsed = double.TryParse(
            numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        if (!parsed)
        {
            _diagnostics.ReportError("E0006", "malformed number", span,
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
        _diagnostics.ReportError(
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
        int start = _position;
        _position = _position + 1;   // consume '#'

        int digitsStart = _position;

        while (!AtEnd && IsHexDigit(Current))
        {
            _position = _position + 1;
        }

        string digits = _source.Text.Substring(digitsStart, _position - digitsStart);

        // If junk follows the hex run, swallow it so the caret covers the whole
        // broken literal rather than pointing at a lone '#'.
        int junkStart = _position;

        while (!AtEnd && char.IsLetterOrDigit(Current))
        {
            _position = _position + 1;
        }

        string junk = _source.Text.Substring(junkStart, _position - junkStart);

        TextSpan span = TextSpan.FromBounds(start, _position);
        string text = _source.GetText(span);

        if (junk.Length > 0)
        {
            _diagnostics.ReportError(
                "E0004",
                "malformed colour literal",
                span,
                $"'{junk[0]}' is not a hex digit",
                "colours are written with the digits 0-9 and a-f, as in '#ff4488'");

            return new Token(TokenKind.Color, span, text, new ColorValue(255, 255, 255));
        }

        if (digits.Length == 3)
        {
            // #rgb shorthand -> #rrggbb, so each digit is doubled up.
            byte r = Convert.ToByte(digits.Substring(0, 1) + digits.Substring(0, 1), 16);
            byte g = Convert.ToByte(digits.Substring(1, 1) + digits.Substring(1, 1), 16);
            byte b = Convert.ToByte(digits.Substring(2, 1) + digits.Substring(2, 1), 16);

            return new Token(TokenKind.Color, span, text, new ColorValue(r, g, b));
        }

        if (digits.Length == 6)
        {
            return new Token(TokenKind.Color, span, text,
                new ColorValue(Hex(digits, 0), Hex(digits, 2), Hex(digits, 4)));
        }

        if (digits.Length == 8)
        {
            return new Token(TokenKind.Color, span, text,
                new ColorValue(Hex(digits, 0), Hex(digits, 2), Hex(digits, 4), Hex(digits, 6)));
        }

        _diagnostics.ReportError(
            "E0004",
            "malformed colour literal",
            span,
            $"expected 3, 6 or 8 hex digits, found {digits.Length}",
            "colours look like '#f48', '#ff4488' or '#ff4488cc'");

        return new Token(TokenKind.Color, span, text, new ColorValue(255, 255, 255));
    }

    private static byte Hex(string s, int i)
    {
        return Convert.ToByte(s.Substring(i, 2), 16);
    }

    private Token LexString()
    {
        int start = _position;
        _position = _position + 1;   // consume the opening quote

        StringBuilder sb = new StringBuilder();

        while (true)
        {
            if (AtEnd || Current == '\n')
            {
                TextSpan unterminated = TextSpan.FromBounds(start, _position);

                _diagnostics.ReportError(
                    "E0002",
                    "unterminated string",
                    unterminated,
                    "this string is never closed",
                    "add a closing '\"' before the end of the line");

                return new Token(TokenKind.String, unterminated,
                    _source.GetText(unterminated), sb.ToString());
            }

            if (Current == '"')
            {
                _position = _position + 1;

                TextSpan closed = TextSpan.FromBounds(start, _position);
                return new Token(TokenKind.String, closed, _source.GetText(closed), sb.ToString());
            }

            if (Current == '\\')
            {
                _position = _position + 1;
                char escape = Current;
                _position = _position + 1;

                bool known = true;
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
                    _diagnostics.ReportWarning(
                        "W0001",
                        $"unknown escape sequence '\\{escape}'",
                        new TextSpan(_position - 2, 2),
                        "this backslash has no effect",
                        @"valid escapes are \n, \t, \r, \\ and \""");
                }

                continue;
            }

            sb.Append(Current);
            _position = _position + 1;
        }
    }

    private Token LexIdentifierOrKeyword()
    {
        int start = _position;

        while (!AtEnd && (char.IsLetterOrDigit(Current) || Current == '_'))
        {
            _position = _position + 1;
        }

        TextSpan span = TextSpan.FromBounds(start, _position);
        string text = _source.GetText(span);

        TokenKind keyword;

        if (Keywords.TryGetValue(text, out keyword))
        {
            return new Token(keyword, span, text);
        }

        return new Token(TokenKind.Identifier, span, text);
    }
}
