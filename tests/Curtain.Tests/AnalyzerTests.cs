using Curtain.Analysis;
using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Tests;

// Tests for the semantic pass. Each test feeds in a snippet and checks it was
// either accepted or rejected with the expected diagnostic code.
public class AnalyzerTests
{
    private static DiagnosticBag Check(string text)
    {
        SourceText source = new SourceText(text, "test.curtain");
        DiagnosticBag diagnostics = new DiagnosticBag();

        List<Token> tokens = new Lexer(source, diagnostics).Tokenize();
        CompilationUnit unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

        // If the snippet doesn't parse, the test itself is wrong.
        Assert.Empty(diagnostics.Sorted());

        new Analyzer(diagnostics, source).Analyze(unit);
        return diagnostics;
    }

    // Runs the snippet and asserts exactly one problem came out.
    private static Diagnostic OneProblem(string text)
    {
        DiagnosticBag diagnostics = Check(text);
        return Assert.Single(diagnostics.Sorted());
    }

    private static void NoProblems(string text)
    {
        Assert.Empty(Check(text).Sorted());
    }

    // Wraps a snippet in the smallest legal program.
    private static string InPattern(string body)
    {
        return "pattern P {\n" + body + "\n}";
    }

    [Fact]
    public void Angle_property_rejects_a_plain_number()
    {
        Diagnostic problem = OneProblem(InPattern("fire bullet { angle: 120 }"));

        Assert.Equal("E2003", problem.Code);
        Assert.Equal("expected an angle, found a number", problem.Message);
    }

    [Fact]
    public void Angle_property_suggests_the_users_own_number_with_the_unit()
    {
        Diagnostic problem = OneProblem(InPattern("fire bullet { angle: 120 }"));

        Assert.Equal("did you mean '120deg'?", problem.Help);
    }

    [Fact]
    public void Wait_rejects_a_plain_number_and_suggests_seconds()
    {
        Diagnostic problem = OneProblem(InPattern("wait 5"));

        Assert.Equal("E2003", problem.Code);
        Assert.Equal("did you mean '5s'?", problem.Help);
    }

    [Fact]
    public void Angle_property_accepts_an_angle()
    {
        NoProblems(InPattern("fire bullet { angle: 120deg }"));
    }

    [Theory]
    [InlineData("var x = 90deg + 90deg")]      // angle + angle -> angle
    [InlineData("var x = 90deg - 30deg")]
    [InlineData("var x = 90deg * 2")]          // angle * number -> angle
    [InlineData("var x = 2 * 90deg")]
    [InlineData("var x = 90deg / 2")]
    [InlineData("var x = 180deg / 60deg")]     // units cancel -> number
    [InlineData("var x = 1s + 500ms")]
    [InlineData("var x = 1s * 3")]
    public void Legal_arithmetic_is_accepted(string statement)
    {
        NoProblems(InPattern(statement));
    }

    [Theory]
    [InlineData("var x = 90deg + 1")]          // the units mistake
    [InlineData("var x = 90deg + 1s")]         // two different units
    [InlineData("var x = 90deg * 90deg")]      // deg squared is not a thing
    [InlineData("var x = #ff4488 + 1")]
    public void Illegal_arithmetic_is_rejected(string statement)
    {
        DiagnosticBag diagnostics = Check(InPattern(statement));

        Assert.NotEmpty(diagnostics.Sorted());
    }

    [Fact]
    public void Dividing_an_angle_by_an_angle_gives_a_number()
    {
        // Dividing angles gives a number, so it is fine as a repeat count.
        NoProblems(InPattern("repeat 360deg / 60deg { despawn }"));
    }

    [Fact]
    public void Comparing_an_angle_with_a_number_is_rejected()
    {
        Diagnostic problem = OneProblem(InPattern("if 90deg > 5 { despawn }"));

        Assert.Equal("E2003", problem.Code);
    }

    [Fact]
    public void Comparing_two_angles_is_fine()
    {
        NoProblems(InPattern("if 90deg > 45deg { despawn }"));
    }

    [Fact]
    public void If_needs_a_true_false_test()
    {
        Diagnostic problem = OneProblem(InPattern("if 90deg { despawn }"));

        Assert.Equal("E2010", problem.Code);
    }

    [Fact]
    public void Undefined_variable_is_reported()
    {
        Diagnostic problem = OneProblem(InPattern("fire bullet { speed: nope }"));

        Assert.Equal("E2001", problem.Code);
    }

    [Fact]
    public void Undefined_variable_suggests_a_near_miss()
    {
        Diagnostic problem = OneProblem(InPattern("var speed = 100\nfire bullet { speed: sped }"));

        Assert.Equal("E2001", problem.Code);
        Assert.Equal("did you mean 'speed'?", problem.Help);
    }

    [Fact]
    public void A_variable_from_an_enclosing_block_is_visible()
    {
        NoProblems(InPattern("var a = 0deg\nrepeat 3 { fire bullet { angle: a } }"));
    }

    [Fact]
    public void A_variable_declared_inside_a_block_is_not_visible_outside_it()
    {
        Diagnostic problem = OneProblem(InPattern("repeat 3 { var a = 0deg }\nfire bullet { angle: a }"));

        Assert.Equal("E2001", problem.Code);
    }

    [Fact]
    public void Declaring_the_same_variable_twice_in_one_block_is_reported()
    {
        Diagnostic problem = OneProblem(InPattern("var a = 1\nvar a = 2"));

        Assert.Equal("E2005", problem.Code);
    }

    [Fact]
    public void Shadowing_a_variable_in_an_inner_block_is_allowed()
    {
        NoProblems(InPattern("var a = 1\nrepeat 3 { var a = 2 }"));
    }

    [Fact]
    public void Two_patterns_with_the_same_name_are_reported()
    {
        Diagnostic problem = OneProblem("pattern P { despawn }\npattern P { despawn }");

        Assert.Equal("E2005", problem.Code);
    }

    [Fact]
    public void Unknown_bullet_type_is_reported_with_a_suggestion()
    {
        Diagnostic problem = OneProblem(
            "bullet Homing { speed: 150 }\npattern P { fire Homng { angle: 0deg } }");

        Assert.Equal("E2002", problem.Code);
        Assert.Equal("did you mean 'Homing'?", problem.Help);
    }

    [Fact]
    public void Unknown_property_is_reported_with_a_suggestion()
    {
        Diagnostic problem = OneProblem(InPattern("fire bullet { sped: 100 }"));

        Assert.Equal("E2004", problem.Code);
        Assert.Equal("did you mean 'speed'?", problem.Help);
    }

    [Fact]
    public void Setting_the_same_property_twice_is_a_warning_not_an_error()
    {
        Diagnostic problem = OneProblem(InPattern("fire bullet { speed: 1, speed: 2 }"));

        Assert.Equal(Severity.Warning, problem.Severity);
    }

    [Fact]
    public void A_bullet_can_assign_its_own_properties_in_on_spawn()
    {
        NoProblems("bullet B {\n speed: 100\n on spawn { wait 1s\n speed = 320 }\n}");
    }

    [Fact]
    public void Assigning_the_wrong_type_to_a_bullet_property_is_reported()
    {
        Diagnostic problem = OneProblem("bullet B {\n speed: 100\n on spawn { angle = 90 }\n}");

        Assert.Equal("E2003", problem.Code);
    }

    [Fact]
    public void It_outside_a_spread_is_reported()
    {
        Diagnostic problem = OneProblem(InPattern("fire bullet { angle: it }"));

        Assert.Equal("E2007", problem.Code);
    }

    [Fact]
    public void It_inside_a_spread_is_an_angle()
    {
        NoProblems(InPattern("spread 7 over 60deg from 90deg { fire bullet { angle: it } }"));
    }

    [Fact]
    public void Repeat_needs_a_plain_count()
    {
        Diagnostic problem = OneProblem(InPattern("repeat 3deg { despawn }"));

        Assert.Equal("E2006", problem.Code);
    }

    [Fact]
    public void Spread_needs_an_angle_for_its_arc()
    {
        Diagnostic problem = OneProblem(InPattern("spread 7 over 60 from 90deg { despawn }"));

        Assert.Equal("E2003", problem.Code);
    }

    [Fact]
    public void Calling_a_pattern_that_does_not_exist_is_reported()
    {
        Diagnostic problem = OneProblem("pattern P { Phase9() }");

        Assert.Equal("E2008", problem.Code);
    }

    [Fact]
    public void A_pattern_can_call_one_declared_further_down_the_file()
    {
        NoProblems("pattern First { Second() }\npattern Second { despawn }");
    }

    [Fact]
    public void Angle_to_player_returns_an_angle()
    {
        NoProblems(InPattern("spread 3 over 25deg from angle_to(player) { fire bullet { angle: it } }"));
    }

    [Fact]
    public void Calling_a_function_that_does_not_exist_is_reported()
    {
        Diagnostic problem = OneProblem(InPattern("var a = angle_too(player)"));

        Assert.Equal("E2001", problem.Code);
        Assert.Equal("did you mean 'angle_to'?", problem.Help);
    }

    [Fact]
    public void Reports_every_problem_in_one_run_rather_than_stopping_at_the_first()
    {
        DiagnosticBag diagnostics = Check(InPattern("fire bullet { angle: 120 }\nwait 5\nrepeat 3deg { despawn }"));

        Assert.Equal(3, diagnostics.Sorted().Count);
    }

    [Theory]
    [InlineData("01_spiral.curtain")]
    [InlineData("02_aimed_fan.curtain")]
    [InlineData("03_boss.curtain")]
    [InlineData("playground.curtain")]
    public void Every_example_passes_the_analyser(string fileName)
    {
        string path = ExamplePath(fileName);

        Assert.True(File.Exists(path), $"missing example file: {path}");

        NoProblems(File.ReadAllText(path));
    }

    // Tests run from bin/Debug/net10.0, so walk up until the examples folder shows up.
    internal static string ExamplePath(string fileName)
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

        return Path.Combine(dir, "examples", fileName);
    }
}
