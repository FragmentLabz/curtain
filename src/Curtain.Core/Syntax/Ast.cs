using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// The abstract syntax tree. Every node carries the span it came from, so later
// phases can point at the exact source text.
public abstract record Node(TextSpan Span);

public abstract record Expr(TextSpan Span) : Node(Span);

public sealed record NumberLiteral(double Value, TextSpan Span) : Expr(Span);

// Always in degrees; the lexer converted any radians.
public sealed record AngleLiteral(double Degrees, TextSpan Span) : Expr(Span);

// Always in seconds; the lexer converted any milliseconds.
public sealed record DurationLiteral(double Seconds, TextSpan Span) : Expr(Span);

public sealed record ColorLiteral(ColorValue Value, TextSpan Span) : Expr(Span);
public sealed record StringLiteral(string Value, TextSpan Span) : Expr(Span);
public sealed record BoolLiteral(bool Value, TextSpan Span) : Expr(Span);

public sealed record IdentifierExpr(string Name, TextSpan Span) : Expr(Span);

// The implicit binding inside a spread body: the current angle.
public sealed record ItExpr(TextSpan Span) : Expr(Span);

// The player, a built-in world reference.
public sealed record PlayerExpr(TextSpan Span) : Expr(Span);

public sealed record UnaryExpr(UnaryOp Op, Expr Operand, TextSpan Span) : Expr(Span);
public sealed record BinaryExpr(Expr Left, BinaryOp Op, Expr Right, TextSpan Span) : Expr(Span);
public sealed record CallExpr(Expr Callee, IReadOnlyList<Expr> Arguments, TextSpan Span) : Expr(Span);
public sealed record MemberExpr(Expr Target, string Name, TextSpan Span) : Expr(Span);

// Stands in for an expression the parser could not read, so one syntax error
// does not stop the rest of the file.
public sealed record ErrorExpr(TextSpan Span) : Expr(Span);

public enum UnaryOp { Negate, Not }

public enum BinaryOp
{
    Add, Subtract, Multiply, Divide, Modulo,
    Equal, NotEqual, Less, LessEqual, Greater, GreaterEqual,
    And, Or
}

public abstract record Stmt(TextSpan Span) : Node(Span);

public sealed record Block(IReadOnlyList<Stmt> Statements, TextSpan Span) : Node(Span);

public sealed record VarDecl(string Name, Expr Initialiser, TextSpan NameSpan, TextSpan Span) : Stmt(Span);

public sealed record AssignStmt(Expr Target, AssignOp Op, Expr Value, TextSpan Span) : Stmt(Span);

public sealed record RepeatStmt(Expr Count, Block Body, TextSpan Span) : Stmt(Span);

public sealed record WaitStmt(Expr Duration, TextSpan Span) : Stmt(Span);

// fire bullet { ... } or fire Homing { ... }.
// BulletType is null for the anonymous form.
public sealed record FireStmt(
    string? BulletType,
    IReadOnlyList<PropertyInit> Properties,
    TextSpan Span) : Stmt(Span);

// spread 7 over 60deg from angle_to(player) { ... }
public sealed record SpreadStmt(Expr Count, Expr Arc, Expr From, Block Body, TextSpan Span) : Stmt(Span);

public sealed record ParallelStmt(Block Body, TextSpan Span) : Stmt(Span);

public sealed record IfStmt(Expr Condition, Block Then, Block? Else, TextSpan Span) : Stmt(Span);

public sealed record DespawnStmt(TextSpan Span) : Stmt(Span);

// turn toward player over 0.5s
public sealed record TurnStmt(Expr Target, Expr? Duration, TextSpan Span) : Stmt(Span);

// A pattern invoked as a statement: Phase1().
public sealed record CallStmt(CallExpr Call, TextSpan Span) : Stmt(Span);

public sealed record ErrorStmt(TextSpan Span) : Stmt(Span);

public enum AssignOp { Assign, Add, Subtract, Multiply, Divide }

public abstract record Decl(TextSpan Span) : Node(Span);

public sealed record PatternDecl(string Name, Block Body, TextSpan NameSpan, TextSpan Span) : Decl(Span);

public sealed record BulletDecl(
    string Name,
    IReadOnlyList<PropertyInit> Properties,
    Block? OnSpawn,
    TextSpan NameSpan,
    TextSpan Span) : Decl(Span);

public sealed record ErrorDecl(TextSpan Span) : Decl(Span);

// One name: value pair inside a bullet or fire block.
public sealed record PropertyInit(string Name, Expr Value, TextSpan NameSpan, TextSpan Span) : Node(Span);

// The root: everything in one source file.
public sealed record CompilationUnit(IReadOnlyList<Decl> Declarations, TextSpan Span) : Node(Span);
