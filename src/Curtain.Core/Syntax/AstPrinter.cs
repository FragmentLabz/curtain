using System.Text;

namespace Curtain.Core.Syntax;

/// <summary>
/// Renders the AST as an indented tree.
///
/// This exists for two reasons: it is the fastest way to see whether the parser
/// built what you meant, and it makes the compiler's internals visible in a
/// demo. "Here is the tree my parser produced" is a far better ten seconds of
/// video than a claim that a parser exists.
/// </summary>
public static class AstPrinter
{
    public static string Print(Node node)
    {
        var sb = new StringBuilder();
        Write(sb, node, string.Empty, isLast: true, isRoot: true);
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, Node node, string indent, bool isLast, bool isRoot = false)
    {
        if (!isRoot)
        {
            sb.Append(indent);
            sb.Append(isLast ? "└─ " : "├─ ");
        }

        sb.AppendLine(Describe(node));

        var childIndent = isRoot ? string.Empty : indent + (isLast ? "   " : "│  ");
        var children = Children(node).ToList();

        for (var i = 0; i < children.Count; i++)
            Write(sb, children[i], childIndent, i == children.Count - 1);
    }

    private static string Describe(Node node) => node switch
    {
        CompilationUnit u => $"CompilationUnit ({u.Declarations.Count} declarations)",

        PatternDecl p => $"Pattern '{p.Name}'",
        BulletDecl b => $"Bullet '{b.Name}'" +
                        (b.Properties.Count > 0 ? $" ({b.Properties.Count} properties)" : "") +
                        (b.OnSpawn is not null ? " +on spawn" : ""),
        ErrorDecl => "<error declaration>",

        Block b => $"Block ({b.Statements.Count} statements)",
        PropertyInit p => $"Property '{p.Name}'",

        VarDecl v => $"Var '{v.Name}'",
        AssignStmt a => $"Assign {Symbol(a.Op)}",
        RepeatStmt => "Repeat",
        WaitStmt => "Wait",
        FireStmt f => $"Fire {f.BulletType ?? "<anonymous bullet>"}",
        SpreadStmt => "Spread",
        ParallelStmt => "Parallel",
        IfStmt i => i.Else is null ? "If" : "If/Else",
        DespawnStmt => "Despawn",
        TurnStmt t => t.Duration is null ? "Turn" : "Turn (over duration)",
        CallStmt => "CallStatement",
        ErrorStmt => "<error statement>",

        NumberLiteral n => $"Number {n.Value:0.####}",
        AngleLiteral a => $"Angle {a.Degrees:0.####}deg",
        DurationLiteral d => $"Duration {d.Seconds:0.####}s",
        ColorLiteral c => $"Color {c.Value}",
        StringLiteral s => $"String \"{s.Value}\"",
        BoolLiteral b => $"Bool {(b.Value ? "true" : "false")}",
        IdentifierExpr i => $"Identifier '{i.Name}'",
        ItExpr => "It",
        PlayerExpr => "Player",
        UnaryExpr u => $"Unary {(u.Op == UnaryOp.Negate ? "-" : "!")}",
        BinaryExpr b => $"Binary {Symbol(b.Op)}",
        CallExpr c => $"Call ({c.Arguments.Count} arguments)",
        MemberExpr m => $"Member '.{m.Name}'",
        ErrorExpr => "<error expression>",

        _ => node.GetType().Name
    };

    private static IEnumerable<Node> Children(Node node)
    {
        switch (node)
        {
            case CompilationUnit u:
                foreach (var d in u.Declarations) yield return d;
                break;

            case PatternDecl p:
                yield return p.Body;
                break;

            case BulletDecl b:
                foreach (var p in b.Properties) yield return p;
                if (b.OnSpawn is not null) yield return b.OnSpawn;
                break;

            case Block b:
                foreach (var s in b.Statements) yield return s;
                break;

            case PropertyInit p:
                yield return p.Value;
                break;

            case VarDecl v:
                yield return v.Initialiser;
                break;

            case AssignStmt a:
                yield return a.Target;
                yield return a.Value;
                break;

            case RepeatStmt r:
                yield return r.Count;
                yield return r.Body;
                break;

            case WaitStmt w:
                yield return w.Duration;
                break;

            case FireStmt f:
                foreach (var p in f.Properties) yield return p;
                break;

            case SpreadStmt s:
                yield return s.Count;
                yield return s.Arc;
                yield return s.From;
                yield return s.Body;
                break;

            case ParallelStmt p:
                yield return p.Body;
                break;

            case IfStmt i:
                yield return i.Condition;
                yield return i.Then;
                if (i.Else is not null) yield return i.Else;
                break;

            case TurnStmt t:
                yield return t.Target;
                if (t.Duration is not null) yield return t.Duration;
                break;

            case CallStmt c:
                yield return c.Call;
                break;

            case UnaryExpr u:
                yield return u.Operand;
                break;

            case BinaryExpr b:
                yield return b.Left;
                yield return b.Right;
                break;

            case CallExpr c:
                yield return c.Callee;
                foreach (var a in c.Arguments) yield return a;
                break;

            case MemberExpr m:
                yield return m.Target;
                break;
        }
    }

    private static string Symbol(BinaryOp op) => op switch
    {
        BinaryOp.Add => "+",
        BinaryOp.Subtract => "-",
        BinaryOp.Multiply => "*",
        BinaryOp.Divide => "/",
        BinaryOp.Modulo => "%",
        BinaryOp.Equal => "==",
        BinaryOp.NotEqual => "!=",
        BinaryOp.Less => "<",
        BinaryOp.LessEqual => "<=",
        BinaryOp.Greater => ">",
        BinaryOp.GreaterEqual => ">=",
        BinaryOp.And => "&&",
        BinaryOp.Or => "||",
        _ => "?"
    };

    private static string Symbol(AssignOp op) => op switch
    {
        AssignOp.Assign => "=",
        AssignOp.Add => "+=",
        AssignOp.Subtract => "-=",
        AssignOp.Multiply => "*=",
        AssignOp.Divide => "/=",
        _ => "?"
    };
}
