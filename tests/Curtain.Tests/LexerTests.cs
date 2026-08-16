using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Tests;

public class LexerTests
{
    private static (List<Token> Tokens, DiagnosticBag Diagnostics) Lex(string text)
    {
        var source = new SourceText(text, "test.curtain");
        var diagnostics = new DiagnosticBag();
        var tokens = new Lexer(source, diagnostics).Tokenize();
        return (tokens, diagnostics);
    }

    private static List<Token> LexClean(string text)
    {
        var (tokens, diagnostics) = Lex(text);
        Assert.Empty(diagnostics.Sorted());
        return tokens;
    }

    // ── the basics ──────────────────────────────────────────────────────────

    [Fact]
    public void Empty_input_produces_only_end_of_file()
    {
        var tokens = LexClean("");

        var token = Assert.Single(tokens);
        Assert.Equal(TokenKind.EndOfFile, token.Kind);
    }

    [Fact]
    public void Whitespace_and_comments_are_skipped()
    {
        var tokens = LexClean("""
            // a line comment
            /* a block
               comment */
            fire
            """);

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
        var tokens = LexClean("angle_to bullet2 _private");

        Assert.All(tokens.Take(3), t => Assert.Equal(TokenKind.Identifier, t.Kind));
        Assert.Equal("angle_to", tokens[0].Text);
        Assert.Equal("_private", tokens[2].Text);
    }

    [Fact]
    public void Keyword_prefix_is_still_an_identifier()
    {
        // "firearm" must not lex as "fire" + "arm".
        var tokens = LexClean("firearm");

        Assert.Equal(TokenKind.Identifier, tokens[0].Kind);
        Assert.Equal("firearm", tokens[0].Text);
    }

    // ── units: the interesting part ─────────────────────────────────────────

    [Fact]
    public void Plain_numbers_lex_as_numbers()
    {
        var tokens = LexClean("120 0.05");

        Assert.Equal(TokenKind.Number, tokens[0].Kind);
        Assert.Equal(120.0, tokens[0].AsNumber);
        Assert.Equal(0.05, tokens[1].AsNumber, 6);
    }

    [Fact]
    public void Degrees_lex_as_an_angle()
    {
        var token = LexClean("13deg")[0];

        Assert.Equal(TokenKind.Angle, token.Kind);
        Assert.Equal(13.0, token.AsNumber);
    }

    [Fact]
    public void Radians_are_normalised_to_degrees()
    {
        // The whole compiler downstream can now assume "angle means degrees".
        var token = LexClean("3.14159265rad")[0];

        Assert.Equal(TokenKind.Angle, token.Kind);
        Assert.Equal(180.0, token.AsNumber, 4);
    }

    [Fact]
    public void Seconds_lex_as_a_duration()
    {
        var token = LexClean("0.05s")[0];

        Assert.Equal(TokenKind.Duration, token.Kind);
        Assert.Equal(0.05, token.AsNumber, 6);
    }

    [Fact]
    public void Milliseconds_are_normalised_to_seconds()
    {
        var token = LexClean("250ms")[0];

        Assert.Equal(TokenKind.Duration, token.Kind);
        Assert.Equal(0.25, token.AsNumber, 6);
    }

    [Fact]
    public void Member_access_on_a_number_is_not_swallowed_by_the_decimal_rule()
    {
        // `player.x` must lex as three tokens, not as a malformed number.
        var tokens = LexClean("player.x");

        Assert.Equal(TokenKind.Player, tokens[0].Kind);
        Assert.Equal(TokenKind.Dot, tokens[1].Kind);
        Assert.Equal(TokenKind.Identifier, tokens[2].Kind);
    }

    // ── colours ─────────────────────────────────────────────────────────────

    [Fact]
    public void Six_digit_colour_literal()
    {
        var token = LexClean("#ff4488")[0];

        Assert.Equal(TokenKind.Color, token.Kind);
        Assert.Equal(new ColorValue(0xff, 0x44, 0x88), token.AsColor);
    }

    [Fact]
    public void Three_digit_colour_literal_expands()
    {
        var token = LexClean("#f48")[0];

        Assert.Equal(new ColorValue(0xff, 0x44, 0x88), token.AsColor);
    }

    [Fact]
    public void Eight_digit_colour_literal_carries_alpha()
    {
        var token = LexClean("#ff4488cc")[0];

        Assert.Equal(new ColorValue(0xff, 0x44, 0x88, 0xcc), token.AsColor);
    }

    // ── operators ───────────────────────────────────────────────────────────

    [Fact]
    public void Two_character_operators_win_over_one_character_operators()
    {
        var tokens = LexClean("+= -= *= /= == != <= >= && ||");

        Assert.Equal(
        [
            TokenKind.PlusEquals, TokenKind.MinusEquals, TokenKind.StarEquals,
            TokenKind.SlashEquals, TokenKind.EqualsEquals, TokenKind.BangEquals,
            TokenKind.LessEquals, TokenKind.GreaterEquals, TokenKind.AmpAmp,
            TokenKind.PipePipe, TokenKind.EndOfFile
        ], tokens.Select(t => t.Kind));
    }

    // ── strings ─────────────────────────────────────────────────────────────

    [Fact]
    public void Strings_resolve_escapes()
    {
        var token = LexClean("""
            "a\tb\nc"
            """)[0];

        Assert.Equal(TokenKind.String, token.Kind);
        Assert.Equal("a\tb\nc", token.AsString);
    }

    // ── spans ───────────────────────────────────────────────────────────────

    [Fact]
    public void Every_token_carries_an_accurate_span()
    {
        const string text = "fire bullet";
        var tokens = LexClean(text);

        Assert.Equal(new TextSpan(0, 4), tokens[0].Span);
        Assert.Equal(new TextSpan(5, 6), tokens[1].Span);

        // The span must slice the original text back out exactly.
        Assert.Equal("fire", text[tokens[0].Span.Start..tokens[0].Span.End]);
        Assert.Equal("bullet", text[tokens[1].Span.Start..tokens[1].Span.End]);
    }

    [Fact]
    public void End_of_file_span_sits_at_the_end_of_the_text()
    {
        const string text = "fire";
        var tokens = LexClean(text);

        Assert.Equal(new TextSpan(text.Length, 0), tokens[^1].Span);
    }

    // ── error reporting ─────────────────────────────────────────────────────

    [Fact]
    public void Unknown_unit_suffix_is_reported_and_recovered()
    {
        var (tokens, diagnostics) = Lex("13parsecs");

        var diagnostic = Assert.Single(diagnostics.Sorted());
        Assert.Equal("E0003", diagnostic.Code);
        Assert.Contains("parsecs", diagnostic.Message);
        Assert.NotNull(diagnostic.Help);

        // The caret must point at the suffix, not the whole literal.
        Assert.Equal(2, diagnostic.Span.Start);
        Assert.Equal(7, diagnostic.Span.Length);

        // Recovery: we still emit a usable token so the parser can continue.
        Assert.Equal(TokenKind.Number, tokens[0].Kind);
        Assert.Equal(13.0, tokens[0].AsNumber);
    }

    [Fact]
    public void Unterminated_string_is_reported()
    {
        var (_, diagnostics) = Lex("\"never closed");

        Assert.Equal("E0002", Assert.Single(diagnostics.Sorted()).Code);
    }

    [Fact]
    public void Malformed_colour_is_reported()
    {
        var (_, diagnostics) = Lex("#ff44");

        var diagnostic = Assert.Single(diagnostics.Sorted());
        Assert.Equal("E0004", diagnostic.Code);
        Assert.Contains("found 4", diagnostic.Label);
    }

    [Fact]
    public void Unterminated_block_comment_is_reported()
    {
        var (_, diagnostics) = Lex("/* open forever");

        Assert.Equal("E0005", Assert.Single(diagnostics.Sorted()).Code);
    }

    [Fact]
    public void Unexpected_character_suggests_the_doubled_operator()
    {
        var (_, diagnostics) = Lex("a & b");

        var diagnostic = Assert.Single(diagnostics.Sorted());
        Assert.Equal("E0001", diagnostic.Code);
        Assert.Contains("&&", diagnostic.Help);
    }

    [Fact]
    public void Lexing_continues_after_an_error_so_all_problems_surface_at_once()
    {
        var (_, diagnostics) = Lex("13parsecs & #gg");

        // Three independent mistakes, three diagnostics, one run.
        Assert.Equal(3, diagnostics.Count);
    }

    // ── the real example files must lex cleanly ─────────────────────────────

    [Theory]
    [InlineData("01_spiral.curtain")]
    [InlineData("02_aimed_fan.curtain")]
    [InlineData("03_boss.curtain")]
    public void Example_programs_lex_without_diagnostics(string fileName)
    {
        var path = Path.Combine(RepoRoot(), "examples", fileName);
        Assert.True(File.Exists(path), $"missing example: {path}");

        var (tokens, diagnostics) = Lex(File.ReadAllText(path));

        Assert.Empty(diagnostics.Sorted());
        Assert.True(tokens.Count > 10, "example should produce a real token stream");
        Assert.Equal(TokenKind.EndOfFile, tokens[^1].Kind);
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;

        while (dir is not null && !Directory.Exists(Path.Combine(dir, "examples")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new DirectoryNotFoundException("could not locate repo root");
    }
}
