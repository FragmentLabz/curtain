using Curtain.Analysis;
using Curtain.Backend;
using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Cli;

public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        var command = args[0];
        var path = args.Length > 1 ? args[1] : null;
        var noColor = Environment.GetEnvironmentVariable("NO_COLOR") is not null;

        foreach (var arg in args)
        {
            if (arg == "--no-color") noColor = true;
        }

        if (path is null)
        {
            Console.Error.WriteLine($"error: '{command}' needs a file path");
            return 2;
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"error: no such file: {path}");
            return 2;
        }

        var source = SourceText.FromFile(path);
        var diagnostics = new DiagnosticBag();
        var tokens = new Lexer(source, diagnostics).Tokenize();

        switch (command)
        {
            case "tokens":
                PrintTokens(tokens);
                break;

            case "parse":
            {
                var unit = new Parser(tokens, diagnostics).ParseCompilationUnit();
                if (!diagnostics.HasErrors) Console.Write(AstPrinter.Print(unit));
                break;
            }

            case "check":
            {
                var unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

                // Skip the analyser if parsing failed, or we just pile errors on errors.
                if (!diagnostics.HasErrors)
                {
                    _ = new Analyzer(diagnostics, source).Analyze(unit);
                }

                break;   // diagnostics are reported below
            }

            case "run":
            {
                var unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

                if (diagnostics.HasErrors)
                {
                    break;
                }

                var program = new Analyzer(diagnostics, source).Analyze(unit);

                // Don't run anything unless the file checks out.
                if (diagnostics.HasErrors)
                {
                    break;
                }

                var patternName = ReadOption(args, "--pattern") ?? LastPatternName(program);
                var seconds = ReadNumberOption(args, "--seconds", 3.0);

                if (patternName is null)
                {
                    Console.Error.WriteLine("error: this file declares no patterns to run");
                    return 2;
                }

                var backendName = ReadOption(args, "--backend") ?? "vm";

                RunPattern(program, unit, patternName, seconds,
                    ReadOption(args, "--html"), source.Text, backendName);
                break;
            }

            case "compile":
            {
                var unit = new Parser(tokens, diagnostics).ParseCompilationUnit();
                if (diagnostics.HasErrors) break;

                var program = new Analyzer(diagnostics, source).Analyze(unit);
                if (diagnostics.HasErrors) break;

                var bytecode = new Compiler(program).Compile(unit);
                Console.Write(Disassembler.Print(bytecode));
                break;
            }

            default:
                Console.Error.WriteLine($"error: unknown command '{command}'");
                PrintUsage();
                return 2;
        }

        return ReportDiagnostics(source, diagnostics, noColor);
    }

    private static void RunPattern(
        AnalysisResult program, CompilationUnit unit, string patternName, double seconds,
        string? htmlPath, string sourceCode, string backendName)
    {
        var world = new World();

        // Both backends implement IBackend, so we can pick one at run time.
        IBackend backend;

        if (backendName == "tree")
        {
            backend = new Interpreter(program, world);
        }
        else
        {
            backend = new VirtualMachine(new Compiler(program).Compile(unit), world);
        }

        // Only record where every bullet went if we are about to draw them.
        var recordTracks = htmlPath is not null;

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = backend.Run(patternName, seconds, recordTracks);
        stopwatch.Stop();

        Console.WriteLine(
            $"running pattern '{patternName}' for {seconds:0.##}s of game time "
            + $"on the {backend.Name}");
        Console.WriteLine();

        Console.WriteLine($"{"TIME",-8} {"TYPE",-12} {"ANGLE",-9} {"SPEED",-8} COLOR");
        Console.WriteLine(new string('─', 52));

        // Patterns can spawn thousands of bullets, so only list the first few.
        var shown = Math.Min(result.Spawns.Count, 20);

        for (var i = 0; i < shown; i++)
        {
            var spawn = result.Spawns[i];

            Console.WriteLine(
                $"{spawn.Time,-8:0.000} {spawn.BulletType,-12} " +
                $"{spawn.Angle,-9:0.0} {spawn.Speed,-8:0.#} {spawn.Color}");
        }

        if (result.Spawns.Count > shown)
        {
            Console.WriteLine($"... and {result.Spawns.Count - shown} more");
        }

        Console.WriteLine();
        Console.WriteLine($"bullets fired    {result.Spawns.Count}");
        Console.WriteLine($"peak on screen   {result.PeakBullets}");
        Console.WriteLine($"alive at the end {result.BulletsAliveAtEnd}");
        Console.WriteLine($"frames simulated {result.FramesRun}");
        Console.WriteLine($"game time        {result.ElapsedSeconds:0.00}s");
        Console.WriteLine($"real time        {stopwatch.Elapsed.TotalMilliseconds:0}ms");

        if (result.FinishedNaturally)
        {
            Console.WriteLine("the pattern ran to its end");
        }

        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine($"runtime error: {error}");
        }

        if (htmlPath is not null)
        {
            var trace = TraceJson.Build(patternName, sourceCode, world, result);
            File.WriteAllText(htmlPath, HtmlPlayer.Build(trace));

            var kb = new FileInfo(htmlPath).Length / 1024;

            Console.WriteLine();
            Console.WriteLine($"wrote {htmlPath} ({kb} KB) — open it in a browser");
        }
    }

    // With no --pattern, use the last one declared.
    private static string? LastPatternName(AnalysisResult program)
    {
        string? last = null;

        foreach (var name in program.Patterns.Keys)
        {
            last = name;
        }

        return last;
    }

    private static string? ReadOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }

        return null;
    }

    private static double ReadNumberOption(string[] args, string name, double fallback)
    {
        var text = ReadOption(args, name);

        if (text is not null && double.TryParse(text, out var value))
        {
            return value;
        }

        return fallback;
    }

    private static int ReportDiagnostics(SourceText source, DiagnosticBag diagnostics, bool noColor)
    {
        if (diagnostics.Count == 0)
        {
            Console.WriteLine(noColor ? "ok: no problems found" : "\u001b[32mok\u001b[0m: no problems found");
            return 0;
        }

        var renderer = new DiagnosticRenderer(source, useColor: !noColor);
        Console.WriteLine();
        Console.Write(renderer.Render(diagnostics.Sorted()));

        var errors = 0;
        var warnings = 0;

        foreach (var d in diagnostics)
        {
            if (d.Severity == Severity.Error) errors++;
            else if (d.Severity == Severity.Warning) warnings++;
        }

        Console.WriteLine();
        Console.WriteLine($"{Plural(errors, "error")}, {Plural(warnings, "warning")}");

        return errors > 0 ? 1 : 0;
    }

    private static string Plural(int count, string noun)
    {
        if (count == 1) return $"1 {noun}";
        return $"{count} {noun}s";
    }

    private static void PrintTokens(IReadOnlyList<Token> tokens)
    {
        Console.WriteLine($"{"KIND",-12} {"SPAN",-14} {"TEXT",-16} VALUE");
        Console.WriteLine(new string('─', 64));

        foreach (var token in tokens)
        {
            string value;

            if (token.Value is null)
            {
                value = string.Empty;
            }
            else if (token.Value is double d)
            {
                value = d.ToString("0.####");
            }
            else
            {
                value = token.Value.ToString() ?? string.Empty;
            }

            var text = token.Text.Replace("\n", "\\n");
            if (text.Length > 15) text = text.Substring(0, 12) + "...";

            Console.WriteLine($"{token.Kind,-12} {token.Span,-14} {text,-16} {value}");
        }

        Console.WriteLine();
        Console.WriteLine($"{tokens.Count} tokens");
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            curtain — a language for bullet patterns

            usage:
              curtain tokens <file>    lex a file and dump the token stream
              curtain parse  <file>    parse a file and print the syntax tree
              curtain check  <file>    lex, parse, type-check, report problems
              curtain compile <file>   check it, then print the bytecode
              curtain run    <file>    check it, compile it, and run the pattern

            options:
              --pattern <name>         which pattern to run (default: the last one)
              --seconds <n>            how long to run it for (default: 3)
              --html <file>            also write a playable HTML animation
              --backend vm|tree        which backend to run on (default: vm)
              --no-color               disable ANSI colour output
            """);
    }
}
