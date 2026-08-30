using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Tests;

public class LexerTests
{
    // Lexes the text and hands back the diagnostics as well, for the tests
    // that care about what went wrong.
    private static List<Token> Lex(string text, out DiagnosticBag diagnostics)
    {
        SourceText source = new SourceText(text, "test.curtain");
        diagnostics = new DiagnosticBag();

        return new Lexer(source, diagnostics).Tokenize();
    }

    // For the tests that expect no diagnostics at all.
    private static List<Token> LexClean(string text)
    {
        DiagnosticBag diagnostics;
        List<Token> tokens = Lex(text, out diagnostics);

        Assert.Empty(diagnostics.Sorted());

        return tokens;
    }

    [Fact]
    public void Empty_input_produces_only_end_of_file()
    {
        List<Token> tokens = LexClean("");

        Token token = Assert.Single(tokens);
        Assert.Equal(TokenKind.EndOfFile, token.Kind);
    }

    [Fact]
    public void Whitespace_and_comments_are_skipped()
    {
        List<Token> tokens = LexClean(@"// a line comment
/* a block
   comment */
fire");

        Assert.Equal(TokenKind.Fire, tokens[0].Kind);
        Assert.Equal(TokenKind.EndOfFile, tokens[1].Kind);
    }

    [Theory]
    [InlineData("pattern", TokenKind.Pattern)]
    [InlineData("bullet", TokenKind.Bullet)]
    [InlineData("repeat", TokenKind.Repeat)]
    [InlineData("wait", TokenKind.Wait)]
    [InlineData("spread", TokenKind.Spread)]
    [InlineData("parallel", TokenKind.Parallel)]
    [InlineData("despawn", TokenKind.Despawn)]
    [InlineData("player", TokenKind.Player)]
    public void Keywords_are_recognised(string text, TokenKind expected)
    {
        Assert.Equal(expected, LexClean(text)[0].Kind);
    }

    [Fact]
    public void Identifiers_may_contain_underscores_and_digits()
    {
        List<Token> tokens = LexClean("angle_to bullet2 _private");

        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(TokenKind.Identifier, tokens[i].Kind);
        }

        Assert.Equal("angle_to", tokens[0].Text);
        Assert.Equal("_private", tokens[2].Text);
    }

    [Fact]
    public void Keyword_prefix_is_still_an_identifier()
    {
        // "firearm" must not lex as "fire" + "arm".
        List<Token> tokens = LexClean("firearm");

        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal("firearm", tokens[0].Text);
    }

    [Fact]
    public void Plain_numbers_lex_as_numbers()
    {
        List<Token> tokens = LexClean("120 0.05");

        Assert.Equal(TokenKind.Number, tokens[0].Kind);
        Assert.Equal(120.0, tokens[0].AsNumber);
        Assert.Equal(0.05, tokens[1].AsNumber, 6);
    }

    [Fact]
    public void Degrees_lex_as_an_angle()
    {
        Token token = LexClean("13deg")[0];

        Assert.Equal(TokenKind.Angle, token.Kind);
        Assert.Equal(13.0, token.AsNumber);
    }

    [Fact]
    public void Radians_are_normalised_to_degrees()
    {
        // Everything downstream can assume an angle is in degrees.
        Token token = LexClean("3.14159265rad")[0];

        Assert.Equal(TokenKind.Angle, token.Kind);
        Assert.Equal(180.0, token.AsNumber, 4);
    }

    [Fact]
    public void Seconds_lex_as_a_duration()
    {
        Token token = LexClean("0.05s")[0];

        Assert.Equal(TokenKind.Duration, token.Kind);
        Assert.Equal(0.05, token.AsNumber, 6);
    }

    [Fact]
    public void Milliseconds_are_normalised_to_seconds()
    {
        Token token = LexClean("250ms")[0];

        Assert.Equal(TokenKind.Duration, token.Kind);
        Assert.Equal(0.25, token.AsNumber, 6);
    }

    [Fact]
    public void Member_access_on_a_number_is_not_swallowed_by_the_decimal_rule()
    {
        // `player.x` must lex as three tokens, not as a malformed number.
        List<Token> tokens = LexClean("player.x");

        Assert.Equal(TokenKind.Player, tokens[0].Kind);
        Assert.Equal(TokenKind.Dot, tokens[1].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[2].Kind);
    }

    [Fact]
    public void Six_digit_colour_literal()
    {
        Token token = LexClean("#ff4488")[0];

        Assert.Equal(TokenKind.Color, token.Kind);
        Assert.Equal(new ColorValue(0xff, 0x44, 0x88), token.AsColor);
    }

    [Fact]
    public void Three_digit_colour_literal_expands()
    {
        Token token = LexClean("#f48")[0];

        Assert.Equal(new ColorValue(0xff, 0x44, 0x88), token.AsColor);
    }

    [Fact]
    public void Eight_digit_colour_literal_carries_alpha()
    {
        Token token = LexClean("#ff4488cc")[0];

        Assert.Equal(new ColorValue(0xff, 0x44, 0x88, 0xcc), token.AsColor);
    }

    [Fact]
    public void Two_character_operators_win_over_one_character_operators()
    {
        List<Token> tokens = LexClean("+= -= *= /= == != <= >= && ||");

        List<TokenKind> expected = new List<TokenKind>();
        expected.Add(TokenKind.PlusEquals);
        expected.Add(TokenKind.MinusEquals);
        expected.Add(TokenKind.StarEquals);
        expected.Add(TokenKind.SlashEquals);
        expected.Add(TokenKind.EqualsEquals);
        expected.Add(TokenKind.BangEquals);
        expected.Add(TokenKind.LessEquals);
        expected.Add(TokenKind.GreaterEquals);
        expected.Add(TokenKind.AmpAmp);
        expected.Add(TokenKind.PipePipe);
        expected.Add(TokenKind.EndOfFile);

        List<TokenKind> actual = new List<TokenKind>();

        foreach (Token token in tokens)
        {
            actual.Add(token.Kind);
        }

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Strings_resolve_escapes()
    {
        Token token = LexClean(@"""a\tb\nc""")[0];

        Assert.Equal(TokenKind.String, token.Kind);
        Assert.Equal("a\tb\nc", token.AsString);
    }

    [Fact]
    public void Every_token_carries_an_accurate_span()
    {
        const string text = "fire bullet";
        List<Token> tokens = LexClean(text);

        Assert.Equal(new TextSpan(0, 4), tokens[0].Span);
        Assert.Equal(new TextSpan(5, 6), tokens[1].Span);

        // The span must slice the original text back out exactly.
        Assert.Equal("fire", text.Substring(tokens[0].Span.Start, tokens[0].Span.Length));
        Assert.Equal("bullet", text.Substring(tokens[1].Span.Start, tokens[1].Span.Length));
    }

    [Fact]
    public void End_of_file_span_sits_at_the_end_of_the_text()
    {
        const string text = "fire";
        List<Token> tokens = LexClean(text);

        Assert.Equal(new TextSpan(text.Length, 0), tokens[tokens.Count - 1].Span);
    }

    [Fact]
    public void Unknown_unit_suffix_is_reported_and_recovered()
    {
        DiagnosticBag diagnostics;
        List<Token> tokens = Lex("13parsecs", out diagnostics);

        Diagnostic diagnostic = Assert.Single(diagnostics.Sorted());
        Assert.Equal("E0003", diagnostic.Code);
        Assert.Contains("parsecs", diagnostic.Message);
        Assert.NotNull(diagnostic.Help);

        // The caret must point at the suffix, not the whole literal.
        Assert.Equal(2, diagnostic.Span.Start);
        Assert.Equal(7, diagnostic.Span.Length);

        // We still emit a usable token so the parser can carry on.
        Assert.Equal(TokenKind.Number, tokens[0].Kind);
        Assert.Equal(13.0, tokens[0].AsNumber);
    }

    [Fact]
    public void Unterminated_string_is_reported()
    {
        DiagnosticBag diagnostics;
        Lex("\"never closed", out diagnostics);

        Assert.Equal("E0002", Assert.Single(diagnostics.Sorted()).Code);
    }

    [Fact]
    public void Malformed_colour_is_reported()
    {
        DiagnosticBag diagnostics;
        Lex("#ff44", out diagnostics);

        Diagnostic diagnostic = Assert.Single(diagnostics.Sorted());
        Assert.Equal("E0004", diagnostic.Code);
        Assert.Contains("found 4", diagnostic.Label);
    }

    [Fact]
    public void Unterminated_block_comment_is_reported()
    {
        DiagnosticBag diagnostics;
        Lex("/* open forever", out diagnostics);

        Assert.Equal("E0005", Assert.Single(diagnostics.Sorted()).Code);
    }

    [Fact]
    public void Unexpected_character_suggests_the_doubled_operator()
    {
        DiagnosticBag diagnostics;
        Lex("a & b", out diagnostics);

        Diagnostic diagnostic = Assert.Single(diagnostics.Sorted());
        Assert.Equal("E0001", diagnostic.Code);
        Assert.Contains("&&", diagnostic.Help);
    }

    [Fact]
    public void Lexing_continues_after_an_error_so_all_problems_surface_at_once()
    {
        DiagnosticBag diagnostics;
        Lex("13parsecs & #gg", out diagnostics);

        // Three mistakes, three diagnostics, one run.
        Assert.Equal(3, diagnostics.Count);
    }

    [Theory]
    [InlineData("01_spiral.curtain")]
    [InlineData("02_aimed_fan.curtain")]
    [InlineData("03_boss.curtain")]
    public void Example_programs_lex_without_diagnostics(string fileName)
    {
        string path = Path.Combine(RepoRoot(), "examples", fileName);
        Assert.True(File.Exists(path), $"missing example: {path}");

        DiagnosticBag diagnostics;
        List<Token> tokens = Lex(File.ReadAllText(path), out diagnostics);

        Assert.Empty(diagnostics.Sorted());
        Assert.True(tokens.Count > 10, "example should produce a real token stream");
        Assert.Equal(TokenKind.EndOfFile, tokens[tokens.Count - 1].Kind);
    }

    // Walks up from the test binary until it finds the folder with the
    // examples in it, so the tests do not depend on where they are run from.
    private static string RepoRoot()
    {
        string? dir = AppContext.BaseDirectory;

        while (dir != null && !Directory.Exists(Path.Combine(dir, "examples")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        if (dir == null)
        {
            throw new DirectoryNotFoundException("could not locate repo root");
        }

        return dir;
    }
}
