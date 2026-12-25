using System.Globalization;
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

        if (args.Length == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "help")
        {
            PrintUsage();
            return 0;
        }

        string command = args[0];

        string? path = null;

        if (args.Length > 1)
        {
            path = args[1];
        }

        bool noColor = Environment.GetEnvironmentVariable("NO_COLOR") != null;

        foreach (string arg in args)
        {
            if (arg == "--no-color")
            {
                noColor = true;
            }
        }

        if (path == null)
        {
            Console.Error.WriteLine($"error: '{command}' needs a file path");
            return 2;
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"error: no such file: {path}");
            return 2;
        }

        SourceText source = SourceText.FromFile(path);
        DiagnosticBag diagnostics = new DiagnosticBag();
        List<Token> tokens = new Lexer(source, diagnostics).Tokenize();

        switch (command)
        {
            case "tokens":
                PrintTokens(tokens);
                break;

            case "parse":
            {
                CompilationUnit unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

                if (!diagnostics.HasErrors)
                {
                    Console.Write(AstPrinter.Print(unit));
                }

                break;
            }

            case "check":
            {
                CompilationUnit unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

                // Skip the analyser if parsing failed, or we just pile errors on errors.
                if (!diagnostics.HasErrors)
                {
                    new Analyzer(diagnostics, source).Analyze(unit);
                }

                break;   // diagnostics are reported below
            }

            case "run":
            {
                CompilationUnit unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

                if (diagnostics.HasErrors)
                {
                    break;
                }

                AnalysisResult program = new Analyzer(diagnostics, source).Analyze(unit);

                // Don't run anything unless the file checks out.
                if (diagnostics.HasErrors)
                {
                    break;
                }

                string? patternName = ReadOption(args, "--pattern");

                if (patternName == null)
                {
                    patternName = LastPatternName(program);
                }

                if (patternName == null)
                {
                    Console.Error.WriteLine("error: this file declares no patterns to run");
                    return 2;
                }

                if (!program.Patterns.ContainsKey(patternName))
                {
                    Console.Error.WriteLine($"error: no pattern named '{patternName}'");
                    return 2;
                }

                double seconds;

                if (!TryReadSeconds(args, out seconds))
                {
                    Console.Error.WriteLine("error: --seconds needs a number above zero, for example '--seconds 10'");
                    return 2;
                }

                string? backendName = ReadOption(args, "--backend");

                if (backendName == null)
                {
                    backendName = "vm";
                }

                if (backendName != "vm" && backendName != "tree")
                {
                    Console.Error.WriteLine($"error: unknown backend '{backendName}', use 'vm' or 'tree'");
                    return 2;
                }

                bool succeeded = RunPattern(program, unit, patternName, seconds,
                    ReadOption(args, "--html"), source.Text, backendName);

                if (!succeeded)
                {
                    // Still show any warnings, but don't finish on "ok".
                    if (diagnostics.Count > 0)
                    {
                        ReportDiagnostics(source, diagnostics, noColor);
                    }

                    return 1;
                }

                break;
            }

            case "compile":
            {
                CompilationUnit unit = new Parser(tokens, diagnostics).ParseCompilationUnit();

                if (diagnostics.HasErrors)
                {
                    break;
                }

                AnalysisResult program = new Analyzer(diagnostics, source).Analyze(unit);

                if (diagnostics.HasErrors)
                {
                    break;
                }

                BytecodeProgram bytecode = new Compiler(program).Compile(unit);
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

    // Returns false if the pattern hit a runtime error or the HTML could not be written.
    private static bool RunPattern(
        AnalysisResult program, CompilationUnit unit, string patternName, double seconds,
        string? htmlPath, string sourceCode, string backendName)
    {
        World world = new World();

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
        bool recordTracks = htmlPath != null;

        System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
        RunResult result = backend.Run(patternName, seconds, recordTracks);
        stopwatch.Stop();

        Console.WriteLine(
            $"running pattern '{patternName}' for {seconds:0.##}s of game time "
            + $"on the {backend.Name}");
        Console.WriteLine();

        Console.WriteLine($"{"TIME",-8} {"TYPE",-12} {"ANGLE",-9} {"SPEED",-8} COLOR");
        Console.WriteLine(new string('─', 52));

        // Patterns can spawn thousands of bullets, so only list the first few.
        int shown = Math.Min(result.Spawns.Count, 20);

        for (int i = 0; i < shown; i++)
        {
            SpawnEvent spawn = result.Spawns[i];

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

        foreach (string error in result.Errors)
        {
            Console.Error.WriteLine($"runtime error: {error}");
        }

        if (htmlPath != null)
        {
            string trace = TraceJson.Build(patternName, sourceCode, world, result);

            try
            {
                File.WriteAllText(htmlPath, HtmlPlayer.Build(trace));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Console.Error.WriteLine($"error: could not write '{htmlPath}': {e.Message}");
                return false;
            }

            long kb = new FileInfo(htmlPath).Length / 1024;

            Console.WriteLine();
            Console.WriteLine($"wrote {htmlPath} ({kb} KB) — open it in a browser");
        }

        return result.Errors.Count == 0;
    }

    // With no --pattern, use the last one declared.
    private static string? LastPatternName(AnalysisResult program)
    {
        string? last = null;

        foreach (string name in program.Patterns.Keys)
        {
            last = name;
        }

        return last;
    }

    // Finds "--name value" in the command line and gives back the value.
    private static string? ReadOption(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name)
            {
                return args[i + 1];
            }
        }

        return null;
    }

    // Reads --seconds, or 3 if it was not given. False means it was given but
    // is not a usable number.
    private static bool TryReadSeconds(string[] args, out double seconds)
    {
        seconds = 3.0;

        if (Array.IndexOf(args, "--seconds") < 0)
        {
            return true;
        }

        // InvariantCulture so '0.5' means the same thing on every machine.
        return double.TryParse(ReadOption(args, "--seconds"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out seconds)
            && double.IsFinite(seconds)
            && seconds > 0.0;
    }

    private static int ReportDiagnostics(SourceText source, DiagnosticBag diagnostics, bool noColor)
    {
        if (diagnostics.Count == 0)
        {
            if (noColor)
            {
                Console.WriteLine("ok: no problems found");
            }
            else
            {
                Console.WriteLine("\u001b[32mok\u001b[0m: no problems found");
            }

            return 0;
        }

        DiagnosticRenderer renderer = new DiagnosticRenderer(source, !noColor);
        Console.WriteLine();
        Console.Write(renderer.Render(diagnostics.Sorted()));

        int errors = 0;
        int warnings = 0;

        foreach (Diagnostic d in diagnostics)
        {
            if (d.Severity == Severity.Error)
            {
                errors = errors + 1;
            }
            else if (d.Severity == Severity.Warning)
            {
                warnings = warnings + 1;
            }
        }

        Console.WriteLine();
        Console.WriteLine($"{Plural(errors, "error")}, {Plural(warnings, "warning")}");

        if (errors > 0)
        {
            return 1;
        }

        return 0;
    }

    private static string Plural(int count, string noun)
    {
        if (count == 1)
        {
            return $"1 {noun}";
        }

        return $"{count} {noun}s";
    }

    private static void PrintTokens(IReadOnlyList<Token> tokens)
    {
        Console.WriteLine($"{"KIND",-12} {"SPAN",-14} {"TEXT",-16} VALUE");
        Console.WriteLine(new string('─', 64));

        foreach (Token token in tokens)
        {
            string value;

            if (token.Value == null)
            {
                value = string.Empty;
            }
            else if (token.Value is double)
            {
                double d = (double)token.Value;
                value = d.ToString("0.####");
            }
            else
            {
                string? asText = token.Value.ToString();

                if (asText == null)
                {
                    value = string.Empty;
                }
                else
                {
                    value = asText;
                }
            }

            string text = token.Text.Replace("\n", "\\n");

            if (text.Length > 15)
            {
                text = text.Substring(0, 12) + "...";
            }

            Console.WriteLine($"{token.Kind,-12} {token.Span,-14} {text,-16} {value}");
        }

        Console.WriteLine();
        Console.WriteLine($"{tokens.Count} tokens");
    }

    private static void PrintUsage()
    {
        Console.WriteLine(@"curtain — a language for bullet patterns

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
  --no-color               disable ANSI colour output");
    }
}
