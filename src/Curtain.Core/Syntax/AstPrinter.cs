using System.Text;

namespace Curtain.Core.Syntax;

// Renders the AST as an indented tree. Useful for checking that the parser
// built what you meant.
public static class AstPrinter
{
    public static string Print(Node node)
    {
        StringBuilder sb = new StringBuilder();
        WriteRoot(sb, node);

        return sb.ToString();
    }

    // The root line has no branch drawn in front of it.
    private static void WriteRoot(StringBuilder sb, Node node)
    {
        sb.AppendLine(Describe(node));

        List<Node> children = Children(node);

        for (int i = 0; i < children.Count; i++)
        {
            bool last = i == children.Count - 1;
            Write(sb, children[i], string.Empty, last);
        }
    }

    private static void Write(StringBuilder sb, Node node, string indent, bool isLast)
    {
        sb.Append(indent);

        if (isLast)
        {
            sb.Append("└─ ");
        }
        else
        {
            sb.Append("├─ ");
        }

        sb.AppendLine(Describe(node));

        // Children of the last item need no vertical bar carried down.
        string childIndent;

        if (isLast)
        {
            childIndent = indent + "   ";
        }
        else
        {
            childIndent = indent + "│  ";
        }

        List<Node> children = Children(node);

        for (int i = 0; i < children.Count; i++)
        {
            bool last = i == children.Count - 1;
            Write(sb, children[i], childIndent, last);
        }
    }

    private static string Describe(Node node)
    {
        if (node is CompilationUnit)
        {
            CompilationUnit u = (CompilationUnit)node;

            return $"CompilationUnit ({u.Declarations.Count} declarations)";
        }

        if (node is PatternDecl)
        {
            PatternDecl p = (PatternDecl)node;

            return $"Pattern '{p.Name}'";
        }

        if (node is BulletDecl)
        {
            BulletDecl b = (BulletDecl)node;

            string text = $"Bullet '{b.Name}'";

            if (b.Properties.Count > 0)
            {
                text = text + $" ({b.Properties.Count} properties)";
            }

            if (b.OnSpawn != null)
            {
                text = text + " +on spawn";
            }

            return text;
        }

        if (node is ErrorDecl)
        {
            return "<error declaration>";
        }

        if (node is Block)
        {
            Block b = (Block)node;

            return $"Block ({b.Statements.Count} statements)";
        }

        if (node is PropertyInit)
        {
            PropertyInit p = (PropertyInit)node;

            return $"Property '{p.Name}'";
        }

        if (node is VarDecl)
        {
            VarDecl v = (VarDecl)node;

            return $"Var '{v.Name}'";
        }

        if (node is AssignStmt)
        {
            AssignStmt a = (AssignStmt)node;

            return "Assign " + Symbol(a.Op);
        }

        if (node is RepeatStmt)
        {
            return "Repeat";
        }

        if (node is WaitStmt)
        {
            return "Wait";
        }

        if (node is FireStmt)
        {
            FireStmt f = (FireStmt)node;

            if (f.BulletType == null)
            {
                return "Fire <anonymous bullet>";
            }

            return "Fire " + f.BulletType;
        }

        if (node is SpreadStmt)
        {
            return "Spread";
        }

        if (node is ParallelStmt)
        {
            return "Parallel";
        }

        if (node is IfStmt)
        {
            IfStmt i = (IfStmt)node;

            if (i.Else == null)
            {
                return "If";
            }

            return "If/Else";
        }

        if (node is DespawnStmt)
        {
            return "Despawn";
        }

        if (node is TurnStmt)
        {
            TurnStmt t = (TurnStmt)node;

            if (t.Duration == null)
            {
                return "Turn";
            }

            return "Turn (over duration)";
        }

        if (node is CallStmt)
        {
            return "CallStatement";
        }

        if (node is ErrorStmt)
        {
            return "<error statement>";
        }

        if (node is NumberLiteral)
        {
            NumberLiteral n = (NumberLiteral)node;

            return $"Number {n.Value:0.####}";
        }

        if (node is AngleLiteral)
        {
            AngleLiteral a = (AngleLiteral)node;

            return $"Angle {a.Degrees:0.####}deg";
        }

        if (node is DurationLiteral)
        {
            DurationLiteral d = (DurationLiteral)node;

            return $"Duration {d.Seconds:0.####}s";
        }

        if (node is ColorLiteral)
        {
            ColorLiteral c = (ColorLiteral)node;

            return "Color " + c.Value;
        }

        if (node is StringLiteral)
        {
            StringLiteral s = (StringLiteral)node;

            return "String \"" + s.Value + "\"";
        }

        if (node is BoolLiteral)
        {
            BoolLiteral b = (BoolLiteral)node;

            if (b.Value)
            {
                return "Bool true";
            }

            return "Bool false";
        }

        if (node is IdentifierExpr)
        {
            IdentifierExpr i = (IdentifierExpr)node;

            return $"Identifier '{i.Name}'";
        }

        if (node is ItExpr)
        {
            return "It";
        }

        if (node is PlayerExpr)
        {
            return "Player";
        }

        if (node is UnaryExpr)
        {
            UnaryExpr u = (UnaryExpr)node;

            if (u.Op == UnaryOp.Negate)
            {
                return "Unary -";
            }

            return "Unary !";
        }

        if (node is BinaryExpr)
        {
            BinaryExpr b = (BinaryExpr)node;

            return "Binary " + Symbol(b.Op);
        }

        if (node is CallExpr)
        {
            CallExpr c = (CallExpr)node;

            return $"Call ({c.Arguments.Count} arguments)";
        }

        if (node is MemberExpr)
        {
            MemberExpr m = (MemberExpr)node;

            return $"Member '.{m.Name}'";
        }

        if (node is ErrorExpr)
        {
            return "<error expression>";
        }

        return node.GetType().Name;
    }

    // The child nodes of a node, in the order they should be printed.
    private static List<Node> Children(Node node)
    {
        List<Node> children = new List<Node>();

        if (node is CompilationUnit)
        {
            CompilationUnit u = (CompilationUnit)node;

            foreach (Decl d in u.Declarations)
            {
                children.Add(d);
            }
        }
        else if (node is PatternDecl)
        {
            PatternDecl p = (PatternDecl)node;

            children.Add(p.Body);
        }
        else if (node is BulletDecl)
        {
            BulletDecl b = (BulletDecl)node;

            foreach (PropertyInit p in b.Properties)
            {
                children.Add(p);
            }

            if (b.OnSpawn != null)
            {
                children.Add(b.OnSpawn);
            }
        }
        else if (node is Block)
        {
            Block b = (Block)node;

            foreach (Stmt s in b.Statements)
            {
                children.Add(s);
            }
        }
        else if (node is PropertyInit)
        {
            PropertyInit p = (PropertyInit)node;

            children.Add(p.Value);
        }
        else if (node is VarDecl)
        {
            VarDecl v = (VarDecl)node;

            children.Add(v.Initialiser);
        }
        else if (node is AssignStmt)
        {
            AssignStmt a = (AssignStmt)node;

            children.Add(a.Target);
            children.Add(a.Value);
        }
        else if (node is RepeatStmt)
        {
            RepeatStmt r = (RepeatStmt)node;

            children.Add(r.Count);
            children.Add(r.Body);
        }
        else if (node is WaitStmt)
        {
            WaitStmt w = (WaitStmt)node;

            children.Add(w.Duration);
        }
        else if (node is FireStmt)
        {
            FireStmt f = (FireStmt)node;

            foreach (PropertyInit p in f.Properties)
            {
                children.Add(p);
            }
        }
        else if (node is SpreadStmt)
        {
            SpreadStmt s = (SpreadStmt)node;

            children.Add(s.Count);
            children.Add(s.Arc);
            children.Add(s.From);
            children.Add(s.Body);
        }
        else if (node is ParallelStmt)
        {
            ParallelStmt p = (ParallelStmt)node;

            children.Add(p.Body);
        }
        else if (node is IfStmt)
        {
            IfStmt i = (IfStmt)node;

            children.Add(i.Condition);
            children.Add(i.Then);

            if (i.Else != null)
            {
                children.Add(i.Else);
            }
        }
        else if (node is TurnStmt)
        {
            TurnStmt t = (TurnStmt)node;

            children.Add(t.Target);

            if (t.Duration != null)
            {
                children.Add(t.Duration);
            }
        }
        else if (node is CallStmt)
        {
            CallStmt c = (CallStmt)node;

            children.Add(c.Call);
        }
        else if (node is UnaryExpr)
        {
            UnaryExpr u = (UnaryExpr)node;

            children.Add(u.Operand);
        }
        else if (node is BinaryExpr)
        {
            BinaryExpr b = (BinaryExpr)node;

            children.Add(b.Left);
            children.Add(b.Right);
        }
        else if (node is CallExpr)
        {
            CallExpr c = (CallExpr)node;

            children.Add(c.Callee);

            foreach (Expr a in c.Arguments)
            {
                children.Add(a);
            }
        }
        else if (node is MemberExpr)
        {
            MemberExpr m = (MemberExpr)node;

            children.Add(m.Target);
        }

        return children;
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
