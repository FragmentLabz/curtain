using Curtain.Analysis;
using Curtain.Backend;
using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Tests;

// Tests for the tree-walking runtime. It records a SpawnEvent for every bullet,
// so the tests can check what was fired without drawing anything.
public class InterpreterTests
{
    private const double Tolerance = 0.001;

    private static AnalysisResult Compile(string text)
    {
        SourceText source = new SourceText(text, "test.curtain");
        DiagnosticBag diagnostics = new DiagnosticBag();

        List<Token> tokens = new Lexer(source, diagnostics).Tokenize();
        CompilationUnit unit = new Parser(tokens, diagnostics).ParseCompilationUnit();
        AnalysisResult program = new Analyzer(diagnostics, source).Analyze(unit);

        // The analyser must be happy before we run anything.
        Assert.Empty(diagnostics.Sorted());

        return program;
    }

    private static RunResult Run(string text, string patternName, double seconds)
    {
        return new Interpreter(Compile(text), new World()).Run(patternName, seconds);
    }

    // Hands back the world as well, for the tests that check where the
    // bullets ended up rather than what was fired.
    private static RunResult RunWithWorld(
        string text, string patternName, double seconds, out World world)
    {
        world = new World();

        return new Interpreter(Compile(text), world).Run(patternName, seconds);
    }

    [Fact]
    public void A_single_fire_produces_a_single_bullet()
    {
        RunResult result = Run("pattern P { fire bullet { speed: 120, angle: 0deg } }", "P", 1.0);

        SpawnEvent spawn = Assert.Single(result.Spawns);

        Assert.Equal(120.0, spawn.Speed, Tolerance);
        Assert.Equal(0.0, spawn.Angle, Tolerance);
    }

    [Fact]
    public void Repeat_fires_once_per_iteration()
    {
        RunResult result = Run("pattern P { repeat 5 { fire bullet { speed: 100 } } }", "P", 1.0);

        Assert.Equal(5, result.Spawns.Count);
    }

    [Fact]
    public void Properties_default_when_they_are_not_set()
    {
        RunResult result = Run("pattern P { fire bullet { angle: 0deg } }", "P", 0.1);

        Assert.Equal(100.0, Assert.Single(result.Spawns).Speed, Tolerance);
    }

    [Fact]
    public void A_named_bullet_type_supplies_its_own_defaults()
    {
        string text =
            "bullet Homing {\n speed: 150\n color: #ffcc00\n}\n" +
            "pattern P { fire Homing { angle: 45deg } }";

        SpawnEvent spawn = Assert.Single(Run(text, "P", 0.1).Spawns);

        Assert.Equal("Homing", spawn.BulletType);
        Assert.Equal(150.0, spawn.Speed, Tolerance);   // from the declaration
        Assert.Equal(45.0, spawn.Angle, Tolerance);    // from the fire
        Assert.Equal("#ffcc00", spawn.Color);
    }

    [Fact]
    public void Wait_spaces_bullets_out_in_time()
    {
        string text = "pattern P { repeat 4 { fire bullet { speed: 1 }\n wait 0.5s } }";

        RunResult result = Run(text, "P", 2.5);

        Assert.Equal(4, result.Spawns.Count);
        Assert.Equal(0.0, result.Spawns[0].Time, Tolerance);
        Assert.Equal(0.5, result.Spawns[1].Time, Tolerance);
        Assert.Equal(1.0, result.Spawns[2].Time, Tolerance);
        Assert.Equal(1.5, result.Spawns[3].Time, Tolerance);
    }

    [Fact]
    public void Waiting_does_not_drift_over_a_long_run()
    {
        // Time is summed 60 times a second, so a wait that isn't a whole number
        // of frames drifts unless the scheduler compensates. 0.05s is one of those.
        string text = "pattern P { repeat 100 { fire bullet { speed: 1 }\n wait 0.05s } }";

        RunResult result = Run(text, "P", 6.0);

        Assert.Equal(100, result.Spawns.Count);
        Assert.Equal(4.95, result.Spawns[99].Time, 0.01);
    }

    [Fact]
    public void Spread_places_bullets_evenly_across_the_arc()
    {
        string text = "pattern P { spread 7 over 60deg from 90deg { fire bullet { angle: it } } }";

        RunResult result = Run(text, "P", 0.5);

        Assert.Equal(7, result.Spawns.Count);

        // 7 bullets over 60 degrees is 6 gaps of 10, from 60 to 120.
        Assert.Equal(60.0, result.Spawns[0].Angle, Tolerance);
        Assert.Equal(90.0, result.Spawns[3].Angle, Tolerance);
        Assert.Equal(120.0, result.Spawns[6].Angle, Tolerance);
    }

    [Theory]
    [InlineData(2, 180.0)]
    [InlineData(5, 72.0)]
    [InlineData(8, 45.0)]
    public void A_full_circle_spread_leaves_an_even_gap_all_the_way_round(int count, double gap)
    {
        string text = "pattern P { spread " + count
            + " over 360deg from 0deg { fire bullet { angle: it } } }";

        List<double> angles = new List<double>();

        foreach (SpawnEvent spawn in Run(text, "P", 0.1).Spawns)
        {
            angles.Add(spawn.Angle);
        }

        angles.Sort();
        Assert.Equal(count, angles.Count);

        for (int i = 1; i < angles.Count; i++)
        {
            Assert.Equal(gap, angles[i] - angles[i - 1], 0.001);
        }

        // The gap that wraps past 0 has to match too.
        Assert.Equal(gap, angles[0] + 360.0 - angles[count - 1], 0.001);
    }

    [Fact]
    public void A_spread_of_one_fires_straight_down_the_middle()
    {
        string text = "pattern P { spread 1 over 60deg from 90deg { fire bullet { angle: it } } }";

        SpawnEvent spawn = Assert.Single(Run(text, "P", 0.5).Spawns);

        Assert.Equal(90.0, spawn.Angle, Tolerance);
    }

    [Fact]
    public void Angle_to_player_aims_at_the_player()
    {
        // The player starts directly below the boss, and y grows downwards, so 90.
        string text = "pattern P { fire bullet { angle: angle_to(player) } }";

        Assert.Equal(90.0, Assert.Single(Run(text, "P", 0.1).Spawns).Angle, Tolerance);
    }

    [Fact]
    public void A_variable_updated_in_a_loop_keeps_its_value_between_iterations()
    {
        // `a += 13deg` must update the same variable each time round the loop.
        string text = "pattern P {\n var a = 0deg\n repeat 4 { fire bullet { angle: a }\n a += 13deg } }";

        RunResult result = Run(text, "P", 1.0);

        Assert.Equal(0.0, result.Spawns[0].Angle, Tolerance);
        Assert.Equal(13.0, result.Spawns[1].Angle, Tolerance);
        Assert.Equal(26.0, result.Spawns[2].Angle, Tolerance);
        Assert.Equal(39.0, result.Spawns[3].Angle, Tolerance);
    }

    [Fact]
    public void Angles_wrap_around_instead_of_growing_forever()
    {
        string text = "pattern P {\n var a = 350deg\n repeat 2 { fire bullet { angle: a }\n a += 20deg } }";

        RunResult result = Run(text, "P", 1.0);

        Assert.Equal(350.0, result.Spawns[0].Angle, Tolerance);
        Assert.Equal(10.0, result.Spawns[1].Angle, Tolerance);
    }

    [Fact]
    public void A_bullet_travels_at_its_speed_in_the_direction_it_faces()
    {
        string text = "pattern P { fire bullet { speed: 60, angle: 0deg } }";

        World world;
        RunWithWorld(text, "P", 1.0, out world);

        Bullet bullet = Assert.Single(world.Bullets);

        // 0 degrees points right: one second at 60 px/s. Half a frame of slack,
        // since the bullet spawns partway through a frame.
        Assert.Equal(world.SourceX + 60.0, bullet.X, 1.5);
        Assert.Equal(world.SourceY, bullet.Y, 1.5);
    }

    [Fact]
    public void A_bullet_disappears_once_it_outlives_its_lifetime()
    {
        string text = "pattern P { fire bullet { speed: 10, lifetime: 0.5s } }";

        World world;
        RunWithWorld(text, "P", 2.0, out world);

        Assert.Empty(world.Bullets);
    }

    [Fact]
    public void An_on_spawn_block_runs_alongside_the_pattern_that_fired_it()
    {
        string text =
            "bullet Splitter {\n speed: 90\n" +
            " on spawn {\n wait 0.5s\n" +
            "  spread 5 over 360deg from 0deg { fire bullet { speed: 160, angle: it } }\n" +
            "  despawn\n }\n}\n" +
            "pattern P { fire Splitter { angle: 0deg } }";

        RunResult result = Run(text, "P", 2.0);

        // One splitter, then five more when it bursts.
        Assert.Equal(6, result.Spawns.Count);
        Assert.Equal("Splitter", result.Spawns[0].BulletType);
        Assert.Equal(0.5, result.Spawns[1].Time, 0.05);
    }

    [Fact]
    public void Despawn_removes_the_bullet_from_the_world()
    {
        string text =
            "bullet Brief {\n speed: 10\n on spawn { wait 0.2s\n despawn }\n}\n" +
            "pattern P { fire Brief { angle: 0deg } }";

        World world;
        RunWithWorld(text, "P", 1.0, out world);

        Assert.Empty(world.Bullets);
    }

    [Fact]
    public void Turn_toward_player_ends_up_facing_the_player()
    {
        string text =
            "bullet Homing {\n speed: 0\n" +
            " on spawn { turn toward player over 0.5s }\n}\n" +
            "pattern P { fire Homing { angle: 0deg } }";

        World world;
        RunWithWorld(text, "P", 1.0, out world);

        Bullet bullet = Assert.Single(world.Bullets);

        // Speed 0, so it never moved and the player is still straight down.
        Assert.Equal(90.0, bullet.Angle, 1.0);
    }

    [Fact]
    public void One_pattern_calling_another_runs_it_in_sequence()
    {
        string text =
            "pattern A { fire bullet { speed: 1 }\n wait 1s\n fire bullet { speed: 2 } }\n" +
            "pattern B { A()\n fire bullet { speed: 3 } }";

        RunResult result = Run(text, "B", 3.0);

        Assert.Equal(3, result.Spawns.Count);
        Assert.Equal(1.0, result.Spawns[0].Speed, Tolerance);
        Assert.Equal(2.0, result.Spawns[1].Speed, Tolerance);

        // The third one waits for A to finish, so it lands after the wait.
        Assert.Equal(3.0, result.Spawns[2].Speed, Tolerance);
        Assert.True(result.Spawns[2].Time >= 1.0);
    }

    [Fact]
    public void Parallel_runs_both_patterns_at_the_same_time()
    {
        string text =
            "pattern A { wait 1s\n fire bullet { speed: 1 } }\n" +
            "pattern B { wait 1s\n fire bullet { speed: 2 } }\n" +
            "pattern Both { parallel { A() B() } }";

        RunResult result = Run(text, "Both", 3.0);

        Assert.Equal(2, result.Spawns.Count);

        // In sequence these would be a second apart; in parallel they are not.
        Assert.Equal(result.Spawns[0].Time, result.Spawns[1].Time, 0.05);
    }

    [Fact]
    public void Running_a_pattern_that_does_not_exist_reports_an_error()
    {
        RunResult result = Run("pattern P { despawn }", "Nope", 1.0);

        Assert.Single(result.Errors);
        Assert.Empty(result.Spawns);
    }

    [Fact]
    public void The_spiral_example_fires_a_bullet_every_twentieth_of_a_second()
    {
        string text = File.ReadAllText(AnalyzerTests.ExamplePath("01_spiral.curtain"));

        RunResult result = Run(text, "Spiral", 1.0);

        // 200 bullets, 0.05s apart, so one second gets us 20 of them.
        Assert.Equal(20, result.Spawns.Count);
        Assert.Equal(13.0, result.Spawns[1].Angle, Tolerance);
    }

    [Fact]
    public void The_boss_example_runs_to_its_end_with_hundreds_of_bullets_alive()
    {
        string text = File.ReadAllText(AnalyzerTests.ExamplePath("03_boss.curtain"));

        RunResult result = Run(text, "BossFight", 60.0);

        Assert.Empty(result.Errors);
        Assert.True(result.FinishedNaturally, "the boss pattern should reach its end within 60s");

        // Checks the concurrent spawning in the example actually happens.
        Assert.True(result.PeakBullets > 200, $"expected a busy screen, saw {result.PeakBullets}");
    }
}
