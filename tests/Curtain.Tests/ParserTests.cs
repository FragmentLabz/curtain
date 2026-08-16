using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Tests;

public class ParserTests
{
    private static (CompilationUnit Unit, DiagnosticBag Diagnostics) Parse(string text)
    {
        var source = new SourceText(text, "test.curtain");
        var diagnostics = new DiagnosticBag();
        var tokens = new Lexer(source, diagnostics).Tokenize();
        var unit = new Parser(tokens, diagnostics).ParseCompilationUnit();
        return (unit, diagnostics);
    }

    /// <summary>Parses a bare expression by wrapping it in the smallest legal program.</summary>
    private static Expr Expression(string expressionText)
    {
        var (unit, diagnostics) = Parse($"pattern P {{ var x = {expressionText} }}");
        Assert.Empty(diagnostics.Sorted());

        var pattern = Assert.IsType<PatternDecl>(unit.Declarations[0]);
        return Assert.IsType<VarDecl>(pattern.Body.Statements[0]).Initialiser;
    }

    private static Block BodyOf(string source)
    {
        var (unit, diagnostics) = Parse(source);
        Assert.Empty(diagnostics.Sorted());
        return Assert.IsType<PatternDecl>(unit.Declarations[0]).Body;
    }

    // ── operator precedence ─────────────────────────────────────────────────

    [Fact]
    public void Multiplication_binds_tighter_than_addition()
    {
        // 1 + 2 * 3  ==>  Add(1, Mul(2, 3))
        var expr = Assert.IsType<BinaryExpr>(Expression("1 + 2 * 3"));

        Assert.Equal(BinaryOp.Add, expr.Op);
        Assert.Equal(BinaryOp.Multiply, Assert.IsType<BinaryExpr>(expr.Right).Op);
    }

    [Fact]
    public void Comparison_binds_tighter_than_logical_and()
    {
        var expr = Assert.IsType<BinaryExpr>(Expression("a > 180deg && b != 0"));

        Assert.Equal(BinaryOp.And, expr.Op);
        Assert.Equal(BinaryOp.Greater, Assert.IsType<BinaryExpr>(expr.Left).Op);
        Assert.Equal(BinaryOp.NotEqual, Assert.IsType<BinaryExpr>(expr.Right).Op);
    }

    [Fact]
    public void And_binds_tighter_than_or()
    {
        var expr = Assert.IsType<BinaryExpr>(Expression("a || b && c"));

        Assert.Equal(BinaryOp.Or, expr.Op);
        Assert.Equal(BinaryOp.And, Assert.IsType<BinaryExpr>(expr.Right).Op);
    }

    [Fact]
    public void Parentheses_override_precedence()
    {
        var expr = Assert.IsType<BinaryExpr>(Expression("(1 + 2) * 3"));

        Assert.Equal(BinaryOp.Multiply, expr.Op);
        Assert.Equal(BinaryOp.Add, Assert.IsType<BinaryExpr>(expr.Left).Op);
    }

    [Fact]
    public void Subtraction_is_left_associative()
    {
        // 1 - 2 - 3 must be (1 - 2) - 3, not 1 - (2 - 3).
        var expr = Assert.IsType<BinaryExpr>(Expression("1 - 2 - 3"));

        Assert.Equal(BinaryOp.Subtract, expr.Op);
        Assert.Equal(BinaryOp.Subtract, Assert.IsType<BinaryExpr>(expr.Left).Op);
        Assert.IsType<NumberLiteral>(expr.Right);
    }

    [Theory]
    [InlineData("-1 + 2")]
    [InlineData("-a * b")]
    public void Unary_minus_binds_tighter_than_any_binary_operator(string text)
    {
        var expr = Assert.IsType<BinaryExpr>(Expression(text));
        Assert.IsType<UnaryExpr>(expr.Left);
    }

    // ── postfix: calls and members ──────────────────────────────────────────

    [Fact]
    public void Call_with_an_argument()
    {
        var call = Assert.IsType<CallExpr>(Expression("angle_to(player)"));

        Assert.Equal("angle_to", Assert.IsType<IdentifierExpr>(call.Callee).Name);
        Assert.IsType<PlayerExpr>(Assert.Single(call.Arguments));
    }

    [Fact]
    public void Call_binds_tighter_than_addition()
    {
        var expr = Assert.IsType<BinaryExpr>(Expression("angle_to(player) + 180deg"));

        Assert.IsType<CallExpr>(expr.Left);
        Assert.IsType<AngleLiteral>(expr.Right);
    }

    [Fact]
    public void Member_access()
    {
        var member = Assert.IsType<MemberExpr>(Expression("player.x"));

        Assert.Equal("x", member.Name);
        Assert.IsType<PlayerExpr>(member.Target);
    }

    // ── units survive into the tree ─────────────────────────────────────────

    [Fact]
    public void Radians_reach_the_tree_as_degrees()
    {
        Assert.Equal(90.0, Assert.IsType<AngleLiteral>(Expression("1.5708rad")).Degrees, 2);
    }

    [Fact]
    public void Milliseconds_reach_the_tree_as_seconds()
    {
        Assert.Equal(0.25, Assert.IsType<DurationLiteral>(Expression("250ms")).Seconds, 9);
    }

    // ── statements ──────────────────────────────────────────────────────────

    [Fact]
    public void Spread_statement()
    {
        var body = BodyOf("pattern P { spread 7 over 60deg from angle_to(player) { fire bullet { angle: it } } }");
        var spread = Assert.IsType<SpreadStmt>(body.Statements[0]);

        Assert.IsType<NumberLiteral>(spread.Count);
        Assert.IsType<AngleLiteral>(spread.Arc);
        Assert.IsType<CallExpr>(spread.From);
        Assert.Single(spread.Body.Statements);
    }

    [Fact]
    public void Bullet_declaration_allows_newline_separated_properties_and_on_spawn()
    {
        var (unit, diagnostics) = Parse("bullet H { speed: 150 color: #ffcc00 on spawn { wait 1s despawn } }");
        Assert.Empty(diagnostics.Sorted());

        var bullet = Assert.IsType<BulletDecl>(unit.Declarations[0]);

        Assert.Equal("H", bullet.Name);
        Assert.Equal(2, bullet.Properties.Count);
        Assert.NotNull(bullet.OnSpawn);
        Assert.Equal(2, bullet.OnSpawn!.Statements.Count);
    }

    [Fact]
    public void Fire_with_a_named_bullet_type()
    {
        var body = BodyOf("pattern P { fire Homing { angle: it } }");
        Assert.Equal("Homing", Assert.IsType<FireStmt>(body.Statements[0]).BulletType);
    }

    [Fact]
    public void Fire_anonymous_bullet_has_no_type()
    {
        var body = BodyOf("pattern P { fire bullet { angle: 0deg } }");
        Assert.Null(Assert.IsType<FireStmt>(body.Statements[0]).BulletType);
    }

    [Fact]
    public void Turn_toward_over_duration()
    {
        var body = BodyOf("pattern P { turn toward player over 0.5s }");
        var turn = Assert.IsType<TurnStmt>(body.Statements[0]);

        Assert.IsType<PlayerExpr>(turn.Target);
        Assert.IsType<DurationLiteral>(turn.Duration);
    }

    [Fact]
    public void Parallel_block()
    {
        var body = BodyOf("pattern P { parallel { A() B() } }");
        Assert.Equal(2, Assert.IsType<ParallelStmt>(body.Statements[0]).Body.Statements.Count);
    }

    [Fact]
    public void If_else()
    {
        var body = BodyOf("pattern P { if a > 1 { despawn } else { wait 1s } }");
        Assert.NotNull(Assert.IsType<IfStmt>(body.Statements[0]).Else);
    }

    [Fact]
    public void Assignment_and_compound_assignment()
    {
        var body = BodyOf("pattern P { speed = 320 a += 13deg }");

        Assert.Equal(AssignOp.Assign, Assert.IsType<AssignStmt>(body.Statements[0]).Op);
        Assert.Equal(AssignOp.Add, Assert.IsType<AssignStmt>(body.Statements[1]).Op);
    }

    // ── spans ───────────────────────────────────────────────────────────────

    [Fact]
    public void Spans_survive_parsing_and_slice_the_original_source()
    {
        const string text = "pattern Spiral { var a = 13deg }";
        var (unit, _) = Parse(text);

        var pattern = Assert.IsType<PatternDecl>(unit.Declarations[0]);
        var variable = Assert.IsType<VarDecl>(pattern.Body.Statements[0]);

        Assert.Equal("Spiral", text[pattern.NameSpan.Start..pattern.NameSpan.End]);
        Assert.Equal("13deg", text[variable.Initialiser.Span.Start..variable.Initialiser.Span.End]);
    }

    // ── errors ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("pattern P { var x = }", "E1008")]        // expression expected
    [InlineData("pattern { }", "E1001")]                   // missing name
    [InlineData("var x = 1", "E1002")]                     // statement at top level
    [InlineData("pattern P { fire 5 }", "E1004")]          // fire without a target
    [InlineData("pattern P { 1 + 2 }", "E1007")]           // expression with no effect
    [InlineData("pattern P { spread 7 from 0deg { } }", "E1001")]
    public void Syntax_errors_report_the_expected_code(string source, string expectedCode)
    {
        var (_, diagnostics) = Parse(source);
        Assert.Contains(diagnostics.Sorted(), d => d.Code == expectedCode);
    }

    [Fact]
    public void Parser_recovers_and_still_produces_a_declaration()
    {
        var (unit, _) = Parse("pattern P { var x = } wait 1s }");
        Assert.IsType<PatternDecl>(unit.Declarations[0]);
    }

    [Fact]
    public void One_stray_token_does_not_cascade_into_many_errors()
    {
        // Without resynchronisation this produces a diagnostic per following
        // statement. The whole point of panic-mode recovery is that it doesn't.
        var (_, diagnostics) = Parse("""
            pattern P {
                var a = 0deg
                @
                wait 1s
                fire bullet { speed: 100 }
                wait 1s
                fire bullet { speed: 200 }
            }
            """);

        Assert.True(diagnostics.Count <= 3, $"expected a small error count, got {diagnostics.Count}");
    }

    [Fact]
    public void Unbalanced_braces_terminate_rather_than_hang()
    {
        var (unit, _) = Parse("pattern P { { { { {");
        Assert.NotNull(unit);
    }

    // ── the example programs are the acceptance test ────────────────────────

    [Theory]
    [InlineData("01_spiral.curtain", 1)]
    [InlineData("02_aimed_fan.curtain", 1)]
    [InlineData("03_boss.curtain", 6)]
    [InlineData("playground.curtain", 1)]
    public void Example_programs_parse_without_diagnostics(string fileName, int expectedDeclarations)
    {
        var path = Path.Combine(RepoRoot(), "examples", fileName);
        var (unit, diagnostics) = Parse(File.ReadAllText(path));

        Assert.Empty(diagnostics.Sorted());
        Assert.Equal(expectedDeclarations, unit.Declarations.Count);
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;

        while (dir is not null && !Directory.Exists(Path.Combine(dir, "examples")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new DirectoryNotFoundException("could not locate repo root");
    }
}
