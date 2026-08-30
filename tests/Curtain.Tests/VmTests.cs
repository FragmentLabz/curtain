using Curtain.Analysis;
using Curtain.Backend;
using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Tests;

// Tests for the bytecode compiler and VM. The tests at the bottom run the same
// programs through the tree-walker and the VM and check they agree.
public class VmTests
{
    // Runs the whole front end. The syntax tree comes back through `unit`,
    // because the compiler needs both it and the analyser's tables.
    private static AnalysisResult Compile(string text, out CompilationUnit unit)
    {
        SourceText source = new SourceText(text, "test.curtain");
        DiagnosticBag diagnostics = new DiagnosticBag();

        List<Token> tokens = new Lexer(source, diagnostics).Tokenize();
        unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

        AnalysisResult program = new Analyzer(diagnostics, source).Analyze(unit);

        Assert.Empty(diagnostics.Sorted());

        return program;
    }

    private static BytecodeProgram Bytecode(string text)
    {
        CompilationUnit unit;
        AnalysisResult program = Compile(text, out unit);

        return new Compiler(program).Compile(unit);
    }

    private static RunResult RunOnVm(string text, string patternName, double seconds)
    {
        return new VirtualMachine(Bytecode(text), new World()).Run(patternName, seconds, false);
    }

    private static RunResult RunOnTreeWalker(string text, string patternName, double seconds)
    {
        CompilationUnit unit;
        AnalysisResult program = Compile(text, out unit);

        return new Interpreter(program, new World()).Run(patternName, seconds, false);
    }

    [Fact]
    public void A_pattern_becomes_a_chunk()
    {
        BytecodeProgram bytecode = Bytecode("pattern P { fire bullet { angle: 0deg } }");

        Assert.True(bytecode.PatternChunks.ContainsKey("P"));
        Assert.NotEmpty(bytecode.Chunks[bytecode.PatternChunks["P"]].Code);
    }

    [Fact]
    public void The_whole_spiral_compiles_to_under_thirty_instructions()
    {
        string text =
            "pattern Spiral {\n var a = 0deg\n" +
            " repeat 200 { fire bullet { speed: 120, angle: a, color: #ff4488 }\n" +
            "  a += 13deg\n  wait 0.05s } }";

        Assert.True(Bytecode(text).InstructionCount() < 30);
    }

    [Fact]
    public void An_on_spawn_block_gets_its_own_chunk()
    {
        string text =
            "bullet B {\n speed: 10\n on spawn { wait 1s\n despawn }\n}\n" +
            "pattern P { fire B { angle: 0deg } }";

        BytecodeProgram bytecode = Bytecode(text);

        // One for the pattern, one for the on-spawn block.
        Assert.Equal(2, bytecode.Chunks.Count);
    }

    [Fact]
    public void A_fire_site_records_the_bullet_type_and_its_properties()
    {
        string text =
            "bullet Homing {\n speed: 150\n color: #ffcc00\n}\n" +
            "pattern P { fire Homing { angle: 45deg } }";

        FireSpec spec = Assert.Single(Bytecode(text).Fires);

        Assert.Equal("Homing", spec.BulletTypeName);

        // The declaration's own properties come first, so the ones on the
        // `fire` overwrite them.
        Assert.Equal("speed, color, angle", string.Join(", ", spec.PropertyNames));
    }

    [Fact]
    public void Every_local_variable_gets_a_slot()
    {
        BytecodeProgram bytecode = Bytecode("pattern P {\n var a = 1\n var b = 2\n var c = 3\n}");

        Assert.True(bytecode.Chunks[0].LocalCount >= 3);
    }

    [Fact]
    public void The_disassembler_names_what_each_argument_means()
    {
        string text = "pattern P { fire bullet { speed: 120 } }";
        string listing = Disassembler.Print(Bytecode(text));

        Assert.Contains("PushConst", listing);
        Assert.Contains("Fire", listing);
        Assert.Contains("bullet { speed }", listing);
    }

    [Fact]
    public void The_vm_fires_bullets()
    {
        RunResult result = RunOnVm("pattern P { fire bullet { speed: 120, angle: 45deg } }", "P", 1.0);

        SpawnEvent spawn = Assert.Single(result.Spawns);

        Assert.Equal(120.0, spawn.Speed, 0.001);
        Assert.Equal(45.0, spawn.Angle, 0.001);
    }

    [Fact]
    public void The_vm_reports_a_pattern_that_does_not_exist()
    {
        RunResult result = RunOnVm("pattern P { despawn }", "Nope", 1.0);

        Assert.Single(result.Errors);
    }

    [Fact]
    public void Short_circuit_operators_do_not_evaluate_the_right_hand_side()
    {
        // Checks && compiles to jumps and short-circuits instead of running both sides.
        string text = "pattern P {\n var a = false\n if a && 1 > 0 { despawn }\n fire bullet { speed: 7 } }";

        Assert.Equal(7.0, Assert.Single(RunOnVm(text, "P", 0.5).Spawns).Speed, 0.001);
    }

    private static void AssertBackendsAgree(string text, string patternName, double seconds)
    {
        RunResult tree = RunOnTreeWalker(text, patternName, seconds);
        RunResult vm = RunOnVm(text, patternName, seconds);

        Assert.Empty(tree.Errors);
        Assert.Empty(vm.Errors);

        Assert.Equal(tree.Spawns.Count, vm.Spawns.Count);
        Assert.Equal(tree.PeakBullets, vm.PeakBullets);
        Assert.Equal(tree.FramesRun, vm.FramesRun);
        Assert.Equal(tree.FinishedNaturally, vm.FinishedNaturally);

        for (int i = 0; i < tree.Spawns.Count; i++)
        {
            SpawnEvent a = tree.Spawns[i];
            SpawnEvent b = vm.Spawns[i];

            Assert.Equal(a.Time, b.Time, 0.0001);
            Assert.Equal(a.BulletType, b.BulletType);
            Assert.Equal(a.Angle, b.Angle, 0.0001);
            Assert.Equal(a.Speed, b.Speed, 0.0001);
            Assert.Equal(a.X, b.X, 0.0001);
            Assert.Equal(a.Y, b.Y, 0.0001);
            Assert.Equal(a.Color, b.Color);
        }
    }

    [Theory]
    [InlineData("pattern P { fire bullet { speed: 120, angle: 30deg } }")]
    [InlineData("pattern P { repeat 5 { fire bullet { speed: 100 }\n wait 0.1s } }")]
    [InlineData("pattern P {\n var a = 0deg\n repeat 20 { fire bullet { angle: a }\n a += 13deg\n wait 0.05s } }")]
    [InlineData("pattern P { spread 7 over 60deg from angle_to(player) { fire bullet { angle: it } } }")]
    [InlineData("pattern P { spread 1 over 60deg from 90deg { fire bullet { angle: it } } }")]
    [InlineData("pattern P { spread 3 over 90deg from 0deg { spread 2 over 10deg from it { fire bullet { angle: it } } } }")]
    [InlineData("pattern P {\n var a = 1\n if a > 0 { fire bullet { speed: 1 } } else { fire bullet { speed: 2 } } }")]
    [InlineData("pattern P {\n var a = 350deg\n repeat 3 { fire bullet { angle: a }\n a += 20deg } }")]
    [InlineData("pattern P { fire bullet { speed: 10, lifetime: 0.5s } }")]
    [InlineData("pattern P { repeat 3 { fire bullet { speed: 90 + 10 * 2 } } }")]
    [InlineData("pattern P { fire bullet { angle: 180deg / 2 } }")]
    [InlineData("pattern P { fire bullet { speed: distance_to(player) } }")]
    [InlineData("pattern P { fire bullet { speed: random(10, 20) } }")]
    public void The_vm_matches_the_tree_walker(string text)
    {
        AssertBackendsAgree(text, "P", 3.0);
    }

    [Fact]
    public void The_vm_matches_the_tree_walker_on_bullets_with_scripts()
    {
        string text =
            "bullet Splitter {\n speed: 90\n color: #aa66ff\n" +
            " on spawn {\n wait 0.4s\n" +
            "  spread 5 over 360deg from 0deg { fire bullet { speed: 160, angle: it } }\n" +
            "  despawn\n }\n}\n" +
            "pattern P { repeat 3 { fire Splitter { angle: 0deg }\n wait 0.3s } }";

        AssertBackendsAgree(text, "P", 4.0);
    }

    [Fact]
    public void The_vm_matches_the_tree_walker_on_homing_bullets()
    {
        string text =
            "bullet Homing {\n speed: 150\n" +
            " on spawn { wait 0.3s\n turn toward player over 0.5s\n speed = 320 }\n}\n" +
            "pattern P { fire Homing { angle: 0deg } }";

        AssertBackendsAgree(text, "P", 3.0);
    }

    [Fact]
    public void The_vm_matches_the_tree_walker_on_parallel_patterns()
    {
        string text =
            "pattern A { repeat 4 { fire bullet { speed: 1 }\n wait 0.2s } }\n" +
            "pattern B { repeat 4 { fire bullet { speed: 2 }\n wait 0.3s } }\n" +
            "pattern Both { parallel { A() B() }\n fire bullet { speed: 3 } }";

        AssertBackendsAgree(text, "Both", 4.0);
    }

    [Fact]
    public void A_parallel_branch_can_still_see_variables_declared_before_it()
    {
        // The branch gets its own fiber but keeps the outer frame's locals, so `a` resolves.
        string text =
            "pattern Inner { despawn }\n" +
            "pattern P {\n var a = 42deg\n parallel { fire bullet { angle: a } } }";

        AssertBackendsAgree(text, "P", 1.0);

        Assert.Equal(42.0, Assert.Single(RunOnVm(text, "P", 1.0).Spawns).Angle, 0.001);
    }

    [Fact]
    public void The_vm_matches_the_tree_walker_on_patterns_calling_patterns()
    {
        string text =
            "pattern A { fire bullet { speed: 1 }\n wait 0.5s\n fire bullet { speed: 2 } }\n" +
            "pattern B { A()\n fire bullet { speed: 3 } }";

        AssertBackendsAgree(text, "B", 3.0);
    }

    [Theory]
    [InlineData("01_spiral.curtain", "Spiral", 12.0)]
    [InlineData("02_aimed_fan.curtain", "AimedFan", 12.0)]
    [InlineData("03_boss.curtain", "BossFight", 45.0)]
    public void The_vm_matches_the_tree_walker_on_every_example(
        string fileName, string patternName, double seconds)
    {
        string text = File.ReadAllText(AnalyzerTests.ExamplePath(fileName));

        AssertBackendsAgree(text, patternName, seconds);
    }

    [Fact]
    public void The_boss_example_still_runs_to_its_end_on_the_vm()
    {
        string text = File.ReadAllText(AnalyzerTests.ExamplePath("03_boss.curtain"));

        RunResult result = RunOnVm(text, "BossFight", 60.0);

        Assert.True(result.FinishedNaturally);
        Assert.True(result.PeakBullets > 200, $"expected a busy screen, saw {result.PeakBullets}");
    }
}
