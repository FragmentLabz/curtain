using System.Text;

namespace Curtain.Core.Syntax;

// Renders the AST as an indented tree. Useful for checking that the parser
// built what you meant.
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

        var children = new List<Node>();
        foreach (var child in Children(node)) children.Add(child);

        for (var i = 0; i < children.Count; i++)
            Write(sb, children[i], childIndent, i == children.Count - 1);
    }

    private static string Describe(Node node)
    {
        switch (node)
        {
            case CompilationUnit u:
                return $"CompilationUnit ({u.Declarations.Count} declarations)";

            case PatternDecl p:
                return $"Pattern '{p.Name}'";
            case BulletDecl b:
                return $"Bullet '{b.Name}'" +
                       (b.Properties.Count > 0 ? $" ({b.Properties.Count} properties)" : "") +
                       (b.OnSpawn != null ? " +on spawn" : "");
            case ErrorDecl:
                return "<error declaration>";

            case Block b:
                return $"Block ({b.Statements.Count} statements)";
            case PropertyInit p:
                return $"Property '{p.Name}'";

            case VarDecl v:
                return $"Var '{v.Name}'";
            case AssignStmt a:
                return $"Assign {Symbol(a.Op)}";
            case RepeatStmt:
                return "Repeat";
            case WaitStmt:
                return "Wait";
            case FireStmt f:
                return $"Fire {f.BulletType ?? "<anonymous bullet>"}";
            case SpreadStmt:
                return "Spread";
            case ParallelStmt:
                return "Parallel";
            case IfStmt i:
                return i.Else is null ? "If" : "If/Else";
            case DespawnStmt:
                return "Despawn";
            case TurnStmt t:
                return t.Duration is null ? "Turn" : "Turn (over duration)";
            case CallStmt:
                return "CallStatement";
            case ErrorStmt:
                return "<error statement>";

            case NumberLiteral n:
                return $"Number {n.Value:0.####}";
            case AngleLiteral a:
                return $"Angle {a.Degrees:0.####}deg";
            case DurationLiteral d:
                return $"Duration {d.Seconds:0.####}s";
            case ColorLiteral c:
                return $"Color {c.Value}";
            case StringLiteral s:
                return $"String \"{s.Value}\"";
            case BoolLiteral b:
                return $"Bool {(b.Value ? "true" : "false")}";
            case IdentifierExpr i:
                return $"Identifier '{i.Name}'";
            case ItExpr:
                return "It";
            case PlayerExpr:
                return "Player";
            case UnaryExpr u:
                return $"Unary {(u.Op == UnaryOp.Negate ? "-" : "!")}";
            case BinaryExpr b:
                return $"Binary {Symbol(b.Op)}";
            case CallExpr c:
                return $"Call ({c.Arguments.Count} arguments)";
            case MemberExpr m:
                return $"Member '.{m.Name}'";
            case ErrorExpr:
                return "<error expression>";

            default:
                return node.GetType().Name;
        }
    }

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
                if (b.OnSpawn != null) yield return b.OnSpawn;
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
                if (i.Else != null) yield return i.Else;
                break;

            case TurnStmt t:
                yield return t.Target;
                if (t.Duration != null) yield return t.Duration;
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

    private static string Symbol(BinaryOp op)
    {
        switch (op)
        {
            case BinaryOp.Add: return "+";
            case BinaryOp.Subtract: return "-";
            case BinaryOp.Multiply: return "*";
            case BinaryOp.Divide: return "/";
            case BinaryOp.Modulo: return "%";
            case BinaryOp.Equal: return "==";
            case BinaryOp.NotEqual: return "!=";
            case BinaryOp.Less: return "<";
            case BinaryOp.LessEqual: return "<=";
            case BinaryOp.Greater: return ">";
            case BinaryOp.GreaterEqual: return ">=";
            case BinaryOp.And: return "&&";
            case BinaryOp.Or: return "||";
            default: return "?";
        }
    }

    private static string Symbol(AssignOp op)
    {
        switch (op)
        {
            case AssignOp.Assign: return "=";
            case AssignOp.Add: return "+=";
            case AssignOp.Subtract: return "-=";
            case AssignOp.Multiply: return "*=";
            case AssignOp.Divide: return "/=";
            default: return "?";
        }
    }
}
