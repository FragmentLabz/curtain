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
        var noColor = args.Contains("--no-color") || Environment.GetEnvironmentVariable("NO_COLOR") is not null;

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
                _ = new Parser(tokens, diagnostics).ParseCompilationUnit();
                break;   // diagnostics are reported below

            default:
                Console.Error.WriteLine($"error: unknown command '{command}'");
                PrintUsage();
                return 2;
        }

        return ReportDiagnostics(source, diagnostics, noColor);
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

        var errors = diagnostics.Count(d => d.Severity == Severity.Error);
        var warnings = diagnostics.Count(d => d.Severity == Severity.Warning);

        Console.WriteLine();
        Console.WriteLine($"{Plural(errors, "error")}, {Plural(warnings, "warning")}");

        return errors > 0 ? 1 : 0;
    }

    private static string Plural(int count, string noun) =>
        count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static void PrintTokens(IReadOnlyList<Token> tokens)
    {
        Console.WriteLine($"{"KIND",-12} {"SPAN",-14} {"TEXT",-16} VALUE");
        Console.WriteLine(new string('─', 64));

        foreach (var token in tokens)
        {
            var value = token.Value switch
            {
                null => string.Empty,
                double d => d.ToString("0.####"),
                var v => v.ToString() ?? string.Empty
            };

            var text = token.Text.Replace("\n", "\\n");
            if (text.Length > 15) text = text[..12] + "...";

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
              curtain check  <file>    lex, parse, and report any problems

            options:
              --no-color               disable ANSI colour output
            """);
    }
}
