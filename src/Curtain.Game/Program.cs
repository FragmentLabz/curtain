using Curtain.Analysis;
using Curtain.Backend;
using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Game;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("usage: curtain-game <file.curtain> [--pattern Name]");
            return 2;
        }

        string path = args[0];

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"error: no such file '{path}'");
            return 2;
        }

        string text = File.ReadAllText(path);
        SourceText source = new SourceText(text, path);
        DiagnosticBag diagnostics = new DiagnosticBag();

        Lexer lexer = new Lexer(source, diagnostics);
        Parser parser = new Parser(lexer.Tokenize(), diagnostics);
        CompilationUnit unit = parser.ParseCompilationUnit();
        AnalysisResult program = new Analyzer(diagnostics, source).Analyze(unit);

        // Same front end as the CLI, so a file that fails `curtain check`
        // fails here with the same message.
        if (diagnostics.HasErrors)
        {
            DiagnosticRenderer renderer = new DiagnosticRenderer(source, false);
            Console.Error.Write(renderer.Render(diagnostics.Sorted()));
            return 1;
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

        BytecodeProgram bytecode = new Compiler(program).Compile(unit);

        using (CurtainGame game = new CurtainGame(bytecode, patternName))
        {
            game.Run();
        }

        return 0;
    }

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

    // No --pattern given, so run the last one declared. That is usually the
    // boss in a file that builds up to one.
    private static string? LastPatternName(AnalysisResult program)
    {
        string? last = null;

        foreach (string name in program.Patterns.Keys)
        {
            last = name;
        }

        return last;
    }
}
