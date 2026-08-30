using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// The abstract syntax tree. Every node carries the span it came from, so later
// phases can point at the exact source text.
public abstract class Node
{
    public TextSpan Span;

    protected Node(TextSpan span)
    {
        Span = span;
    }
}

public abstract class Expr : Node
{
    protected Expr(TextSpan span)
        : base(span)
    {
    }
}

public class NumberLiteral : Expr
{
    public double Value;

    public NumberLiteral(double value, TextSpan span)
        : base(span)
    {
        Value = value;
    }
}

// Always in degrees; the lexer converted any radians.
public class AngleLiteral : Expr
{
    public double Degrees;

    public AngleLiteral(double degrees, TextSpan span)
        : base(span)
    {
        Degrees = degrees;
    }
}

// Always in seconds; the lexer converted any milliseconds.
public class DurationLiteral : Expr
{
    public double Seconds;

    public DurationLiteral(double seconds, TextSpan span)
        : base(span)
    {
        Seconds = seconds;
    }
}

public class ColorLiteral : Expr
{
    public ColorValue Value;

    public ColorLiteral(ColorValue value, TextSpan span)
        : base(span)
    {
        Value = value;
    }
}

public class StringLiteral : Expr
{
    public string Value;

    public StringLiteral(string value, TextSpan span)
        : base(span)
    {
        Value = value;
    }
}

public class BoolLiteral : Expr
{
    public bool Value;

    public BoolLiteral(bool value, TextSpan span)
        : base(span)
    {
        Value = value;
    }
}

public class IdentifierExpr : Expr
{
    public string Name;

    public IdentifierExpr(string name, TextSpan span)
        : base(span)
    {
        Name = name;
    }
}

// The implicit binding inside a spread body: the current angle.
public class ItExpr : Expr
{
    public ItExpr(TextSpan span)
        : base(span)
    {
    }
}

// The player, a built-in world reference.
public class PlayerExpr : Expr
{
    public PlayerExpr(TextSpan span)
        : base(span)
    {
    }
}

public class UnaryExpr : Expr
{
    public UnaryOp Op;
    public Expr Operand;

    public UnaryExpr(UnaryOp op, Expr operand, TextSpan span)
        : base(span)
    {
        Op = op;
        Operand = operand;
    }
}

public class BinaryExpr : Expr
{
    public Expr Left;
    public BinaryOp Op;
    public Expr Right;

    public BinaryExpr(Expr left, BinaryOp op, Expr right, TextSpan span)
        : base(span)
    {
        Left = left;
        Op = op;
        Right = right;
    }
}

public class CallExpr : Expr
{
    public Expr Callee;
    public IReadOnlyList<Expr> Arguments;

    public CallExpr(Expr callee, IReadOnlyList<Expr> arguments, TextSpan span)
        : base(span)
    {
        Callee = callee;
        Arguments = arguments;
    }
}

public class MemberExpr : Expr
{
    public Expr Target;
    public string Name;

    public MemberExpr(Expr target, string name, TextSpan span)
        : base(span)
    {
        Target = target;
        Name = name;
    }
}

// Stands in for an expression the parser could not read, so one syntax error
// does not stop the rest of the file.
public class ErrorExpr : Expr
{
    public ErrorExpr(TextSpan span)
        : base(span)
    {
    }
}

public enum UnaryOp { Negate, Not }

public enum BinaryOp
{
    Add, Subtract, Multiply, Divide, Modulo,
    Equal, NotEqual, Less, LessEqual, Greater, GreaterEqual,
    And, Or
}

public abstract class Stmt : Node
{
    protected Stmt(TextSpan span)
        : base(span)
    {
    }
}

public class Block : Node
{
    public IReadOnlyList<Stmt> Statements;

    public Block(IReadOnlyList<Stmt> statements, TextSpan span)
        : base(span)
    {
        Statements = statements;
    }
}

public class VarDecl : Stmt
{
    public string Name;
    public Expr Initialiser;
    public TextSpan NameSpan;

    public VarDecl(string name, Expr initialiser, TextSpan nameSpan, TextSpan span)
        : base(span)
    {
        Name = name;
        Initialiser = initialiser;
        NameSpan = nameSpan;
    }
}

public class AssignStmt : Stmt
{
    public Expr Target;
    public AssignOp Op;
    public Expr Value;

    public AssignStmt(Expr target, AssignOp op, Expr value, TextSpan span)
        : base(span)
    {
        Target = target;
        Op = op;
        Value = value;
    }
}

public class RepeatStmt : Stmt
{
    public Expr Count;
    public Block Body;

    public RepeatStmt(Expr count, Block body, TextSpan span)
        : base(span)
    {
        Count = count;
        Body = body;
    }
}

public class WaitStmt : Stmt
{
    public Expr Duration;

    public WaitStmt(Expr duration, TextSpan span)
        : base(span)
    {
        Duration = duration;
    }
}

// fire bullet { ... } or fire Homing { ... }.
// BulletType is null for the anonymous form.
public class FireStmt : Stmt
{
    public string? BulletType;
    public IReadOnlyList<PropertyInit> Properties;

    public FireStmt(string? bulletType, IReadOnlyList<PropertyInit> properties, TextSpan span)
        : base(span)
    {
        BulletType = bulletType;
        Properties = properties;
    }
}

// spread 7 over 60deg from angle_to(player) { ... }
public class SpreadStmt : Stmt
{
    public Expr Count;
    public Expr Arc;
    public Expr From;
    public Block Body;

    public SpreadStmt(Expr count, Expr arc, Expr from, Block body, TextSpan span)
        : base(span)
    {
        Count = count;
        Arc = arc;
        From = from;
        Body = body;
    }
}

public class ParallelStmt : Stmt
{
    public Block Body;

    public ParallelStmt(Block body, TextSpan span)
        : base(span)
    {
        Body = body;
    }
}

public class IfStmt : Stmt
{
    public Expr Condition;
    public Block Then;

    // Null when the `if` has no `else` branch.
    public Block? Else;

    public IfStmt(Expr condition, Block then, Block? otherwise, TextSpan span)
        : base(span)
    {
        Condition = condition;
        Then = then;
        Else = otherwise;
    }
}

public class DespawnStmt : Stmt
{
    public DespawnStmt(TextSpan span)
        : base(span)
    {
    }
}

// turn toward player over 0.5s
public class TurnStmt : Stmt
{
    public Expr Target;

    // Null for an instant turn, with no `over` part.
    public Expr? Duration;

    public TurnStmt(Expr target, Expr? duration, TextSpan span)
        : base(span)
    {
        Target = target;
        Duration = duration;
    }
}

// A pattern invoked as a statement: Phase1().
public class CallStmt : Stmt
{
    public CallExpr Call;

    public CallStmt(CallExpr call, TextSpan span)
        : base(span)
    {
        Call = call;
    }
}

public class ErrorStmt : Stmt
{
    public ErrorStmt(TextSpan span)
        : base(span)
    {
    }
}

public enum AssignOp { Assign, Add, Subtract, Multiply, Divide }

public abstract class Decl : Node
{
    protected Decl(TextSpan span)
        : base(span)
    {
    }
}

public class PatternDecl : Decl
{
    public string Name;
    public Block Body;
    public TextSpan NameSpan;

    public PatternDecl(string name, Block body, TextSpan nameSpan, TextSpan span)
        : base(span)
    {
        Name = name;
        Body = body;
        NameSpan = nameSpan;
    }
}

public class BulletDecl : Decl
{
    public string Name;
    public IReadOnlyList<PropertyInit> Properties;

    // Null when the bullet type has no `on spawn` block.
    public Block? OnSpawn;

    public TextSpan NameSpan;

    public BulletDecl(string name, IReadOnlyList<PropertyInit> properties, Block? onSpawn,
        TextSpan nameSpan, TextSpan span)
        : base(span)
    {
        Name = name;
        Properties = properties;
        OnSpawn = onSpawn;
        NameSpan = nameSpan;
    }
}

public class ErrorDecl : Decl
{
    public ErrorDecl(TextSpan span)
        : base(span)
    {
    }
}

// One name: value pair inside a bullet or fire block.
public class PropertyInit : Node
{
    public string Name;
    public Expr Value;
    public TextSpan NameSpan;

    public PropertyInit(string name, Expr value, TextSpan nameSpan, TextSpan span)
        : base(span)
    {
        Name = name;
        Value = value;
        NameSpan = nameSpan;
    }
}

// The root: everything in one source file.
public class CompilationUnit : Node
{
    public IReadOnlyList<Decl> Declarations;

    public CompilationUnit(IReadOnlyList<Decl> declarations, TextSpan span)
        : base(span)
    {
        Declarations = declarations;
    }
}
