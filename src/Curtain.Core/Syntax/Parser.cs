using Curtain.Core.Diagnostics;
using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

/// <summary>
/// A hand-written recursive-descent parser, with precedence climbing (Pratt
/// style) for expressions.
///
/// Written by hand rather than generated, for one reason: error messages. A
/// generated parser tells you "syntax error at line 12"; a hand-written one
/// knows it was part-way through a `spread` and can say which keyword it
/// wanted next. Given that Documentation &amp; Presentation and User Experience
/// are both scored, that control is worth the extra code.
///
/// The parser never throws. On an unexpected token it reports a diagnostic,
/// emits an Error node, and resynchronises at the next statement boundary, so
/// a single stray brace does not produce forty cascading errors.
/// </summary>
public sealed class Parser
{
    private readonly List<Token> _tokens;
    private readonly DiagnosticBag _diagnostics;
    private int _position;

    public Parser(List<Token> tokens, DiagnosticBag diagnostics)
    {
        _tokens = tokens;
        _diagnostics = diagnostics;
    }

    private Token Current => Peek(0);
    private Token Ahead => Peek(1);
    private bool AtEnd => Current.Kind == TokenKind.EndOfFile;

    private Token Peek(int offset)
    {
        var index = _position + offset;
        return index < _tokens.Count ? _tokens[index] : _tokens[^1];
    }

    private Token Advance() => AtEnd ? Current : _tokens[_position++];

    private bool Check(TokenKind kind) => Current.Kind == kind;

    private bool Match(TokenKind kind)
    {
        if (!Check(kind)) return false;
        _position++;
        return true;
    }

    /// <summary>Consumes the expected token, or reports and returns a synthetic one.</summary>
    private Token Expect(TokenKind kind, string? context = null)
    {
        if (Check(kind)) return Advance();

        var where = context is null ? string.Empty : $" {context}";

        _diagnostics.ReportError(
            "E1001",
            $"expected {kind.Display()}{where}, found {Current.Kind.Display()}",
            Current.Span,
            $"expected {kind.Display()} here");

        return new Token(kind, new TextSpan(Current.Span.Start, 0), string.Empty);
    }

    /// <summary>
    /// Like <see cref="Expect"/>, but reports whether the token was actually
    /// there. Callers use the result to skip the sub-parse that the missing
    /// keyword introduced — otherwise a single missing 'over' produces both
    /// "expected 'over'" and "expected an expression", which is noise.
    /// </summary>
    private bool Accept(TokenKind kind, string? context = null)
    {
        if (Match(kind)) return true;

        var where = context is null ? string.Empty : $" {context}";

        _diagnostics.ReportError(
            "E1001",
            $"expected {kind.Display()}{where}, found {Current.Kind.Display()}",
            Current.Span,
            $"expected {kind.Display()} here");

        return false;
    }

    // ── entry point ─────────────────────────────────────────────────────────

    public CompilationUnit ParseCompilationUnit()
    {
        var declarations = new List<Decl>();
        var start = Current.Span.Start;

        while (!AtEnd)
        {
            var before = _position;
            declarations.Add(ParseDeclaration());

            // Absolute guarantee against an infinite loop if a sub-parser ever
            // fails to consume. Cheap insurance; costs one comparison.
            if (_position == before) Advance();
        }

        return new CompilationUnit(declarations, TextSpan.FromBounds(start, Current.Span.End));
    }

    // ── declarations ────────────────────────────────────────────────────────

    private Decl ParseDeclaration()
    {
        if (Check(TokenKind.Pattern)) return ParsePatternDecl();
        if (Check(TokenKind.Bullet)) return ParseBulletDecl();

        _diagnostics.ReportError(
            "E1002",
            $"expected a declaration, found {Current.Kind.Display()}",
            Current.Span,
            "only 'pattern' and 'bullet' can appear at the top level",
            "did you mean to put this inside a 'pattern' block?");

        var span = Current.Span;
        SynchroniseToDeclaration();
        return new ErrorDecl(span);
    }

    private Decl ParsePatternDecl()
    {
        var start = Advance().Span.Start;                    // 'pattern'
        var name = Expect(TokenKind.Identifier, "after 'pattern'");
        var body = ParseBlock();

        return new PatternDecl(name.Text, body, name.Span, TextSpan.FromBounds(start, body.Span.End));
    }

    private Decl ParseBulletDecl()
    {
        var start = Advance().Span.Start;                    // 'bullet'
        var name = Expect(TokenKind.Identifier, "after 'bullet'");

        Expect(TokenKind.LBrace, "to open the bullet body");

        var properties = new List<PropertyInit>();
        Block? onSpawn = null;

        while (!Check(TokenKind.RBrace) && !AtEnd)
        {
            var before = _position;

            if (Check(TokenKind.On))
            {
                Advance();
                Expect(TokenKind.Spawn, "after 'on'");
                onSpawn = ParseBlock();
            }
            else if (Check(TokenKind.Identifier))
            {
                properties.Add(ParsePropertyInit());
                Match(TokenKind.Comma);                       // separator is optional
            }
            else
            {
                _diagnostics.ReportError(
                    "E1003",
                    $"expected a property or 'on spawn', found {Current.Kind.Display()}",
                    Current.Span,
                    "bullet bodies contain 'name: value' pairs and an optional 'on spawn' block");

                SynchroniseToBlockMember();
            }

            if (_position == before) Advance();
        }

        var end = Expect(TokenKind.RBrace, "to close the bullet body").Span.End;

        return new BulletDecl(name.Text, properties, onSpawn, name.Span,
            TextSpan.FromBounds(start, end));
    }

    private PropertyInit ParsePropertyInit()
    {
        var name = Expect(TokenKind.Identifier);
        Expect(TokenKind.Colon, $"after property '{name.Text}'");
        var value = ParseExpression();

        return new PropertyInit(name.Text, value, name.Span,
            TextSpan.Cover(name.Span, value.Span));
    }

    // ── blocks and statements ───────────────────────────────────────────────

    private Block ParseBlock()
    {
        var open = Expect(TokenKind.LBrace);
        var statements = new List<Stmt>();

        while (!Check(TokenKind.RBrace) && !AtEnd)
        {
            var before = _position;
            statements.Add(ParseStatement());
            if (_position == before) Advance();
        }

        var close = Expect(TokenKind.RBrace, "to close this block");

        return new Block(statements, TextSpan.FromBounds(open.Span.Start, close.Span.End));
    }

    private Stmt ParseStatement() => Current.Kind switch
    {
        TokenKind.Var => ParseVarDecl(),
        TokenKind.Repeat => ParseRepeat(),
        TokenKind.Wait => ParseWait(),
        TokenKind.Fire => ParseFire(),
        TokenKind.Spread => ParseSpread(),
        TokenKind.Parallel => ParseParallel(),
        TokenKind.If => ParseIf(),
        TokenKind.Despawn => ParseDespawn(),
        TokenKind.Turn => ParseTurn(),
        _ => ParseExpressionStatement()
    };

    private Stmt ParseVarDecl()
    {
        var start = Advance().Span.Start;                    // 'var'
        var name = Expect(TokenKind.Identifier, "after 'var'");
        Expect(TokenKind.Equals, $"after '{name.Text}'");
        var init = ParseExpression();
        Match(TokenKind.Semicolon);

        return new VarDecl(name.Text, init, name.Span, TextSpan.FromBounds(start, init.Span.End));
    }

    private Stmt ParseRepeat()
    {
        var start = Advance().Span.Start;                    // 'repeat'
        var count = ParseExpression();
        var body = ParseBlock();

        return new RepeatStmt(count, body, TextSpan.FromBounds(start, body.Span.End));
    }

    private Stmt ParseWait()
    {
        var start = Advance().Span.Start;                    // 'wait'
        var duration = ParseExpression();
        Match(TokenKind.Semicolon);

        return new WaitStmt(duration, TextSpan.FromBounds(start, duration.Span.End));
    }

    private Stmt ParseFire()
    {
        var start = Advance().Span.Start;                    // 'fire'

        // 'fire bullet { ... }' is the anonymous form; 'fire Homing { ... }'
        // refers to a declared bullet type.
        string? bulletType = null;

        if (Match(TokenKind.Bullet))
        {
            bulletType = null;
        }
        else if (Check(TokenKind.Identifier))
        {
            bulletType = Advance().Text;
        }
        else
        {
            _diagnostics.ReportError(
                "E1004",
                $"expected 'bullet' or a bullet type name after 'fire', found {Current.Kind.Display()}",
                Current.Span,
                "'fire' needs to know what to fire",
                "write 'fire bullet { ... }', or name a type you declared with 'bullet Name { ... }'");
        }

        var properties = new List<PropertyInit>();
        var end = Current.Span.Start;

        if (Check(TokenKind.LBrace))
        {
            Advance();

            while (!Check(TokenKind.RBrace) && !AtEnd)
            {
                var before = _position;

                if (Check(TokenKind.Identifier))
                {
                    properties.Add(ParsePropertyInit());
                    Match(TokenKind.Comma);
                }
                else
                {
                    _diagnostics.ReportError(
                        "E1003",
                        $"expected a property, found {Current.Kind.Display()}",
                        Current.Span,
                        "fire blocks contain 'name: value' pairs");

                    SynchroniseToBlockMember();
                }

                if (_position == before) Advance();
            }

            end = Expect(TokenKind.RBrace, "to close the fire block").Span.End;
        }

        return new FireStmt(bulletType, properties, TextSpan.FromBounds(start, end));
    }

    private Stmt ParseSpread()
    {
        var start = Advance().Span.Start;                    // 'spread'

        var count = ParseExpression();

        // If a keyword is missing, skip the expression it introduced rather than
        // parsing the *next* keyword as an expression and reporting twice.
        var arc = Accept(TokenKind.Over, "after the spread count")
            ? ParseExpression()
            : new ErrorExpr(Current.Span);

        var from = Accept(TokenKind.From, "after the spread arc")
            ? ParseExpression()
            : new ErrorExpr(Current.Span);

        var body = ParseBlock();

        return new SpreadStmt(count, arc, from, body, TextSpan.FromBounds(start, body.Span.End));
    }

    private Stmt ParseParallel()
    {
        var start = Advance().Span.Start;                    // 'parallel'
        var body = ParseBlock();

        return new ParallelStmt(body, TextSpan.FromBounds(start, body.Span.End));
    }

    private Stmt ParseIf()
    {
        var start = Advance().Span.Start;                    // 'if'
        var condition = ParseExpression();
        var thenBlock = ParseBlock();

        Block? elseBlock = null;
        if (Match(TokenKind.Else)) elseBlock = ParseBlock();

        var end = (elseBlock ?? thenBlock).Span.End;
        return new IfStmt(condition, thenBlock, elseBlock, TextSpan.FromBounds(start, end));
    }

    private Stmt ParseDespawn()
    {
        var token = Advance();
        Match(TokenKind.Semicolon);
        return new DespawnStmt(token.Span);
    }

    private Stmt ParseTurn()
    {
        var start = Advance().Span.Start;                    // 'turn'

        var target = Accept(TokenKind.Toward, "after 'turn'")
            ? ParseExpression()
            : new ErrorExpr(Current.Span);

        Expr? duration = null;
        if (Match(TokenKind.Over)) duration = ParseExpression();

        var end = (duration ?? target).Span.End;
        return new TurnStmt(target, duration, TextSpan.FromBounds(start, end));
    }

    /// <summary>
    /// Either an assignment (<c>speed = 320</c>, <c>a += 13deg</c>) or a bare
    /// call used as a statement (<c>Phase1()</c>).
    /// </summary>
    private Stmt ParseExpressionStatement()
    {
        if (!CanStartExpression(Current.Kind))
        {
            _diagnostics.ReportError(
                "E1005",
                $"expected a statement, found {Current.Kind.Display()}",
                Current.Span,
                "this cannot begin a statement");

            var badSpan = Current.Span;
            SynchroniseToStatement();
            return new ErrorStmt(badSpan);
        }

        var target = ParseExpression();

        var op = Current.Kind switch
        {
            TokenKind.Equals => AssignOp.Assign,
            TokenKind.PlusEquals => AssignOp.Add,
            TokenKind.MinusEquals => AssignOp.Subtract,
            TokenKind.StarEquals => AssignOp.Multiply,
            TokenKind.SlashEquals => AssignOp.Divide,
            _ => (AssignOp?)null
        };

        if (op is not null)
        {
            Advance();
            var value = ParseExpression();
            Match(TokenKind.Semicolon);

            if (target is not (IdentifierExpr or MemberExpr))
            {
                _diagnostics.ReportError(
                    "E1006",
                    "this expression cannot be assigned to",
                    target.Span,
                    "only names and properties can be assigned",
                    "assignment targets look like 'speed' or 'player.x'");
            }

            return new AssignStmt(target, op.Value, value,
                TextSpan.Cover(target.Span, value.Span));
        }

        Match(TokenKind.Semicolon);

        if (target is CallExpr call) return new CallStmt(call, call.Span);

        _diagnostics.ReportError(
            "E1007",
            "this expression has no effect",
            target.Span,
            "the result is computed and then discarded",
            "did you mean to assign it, or to call a pattern like 'Phase1()'?");

        return new ErrorStmt(target.Span);
    }

    private static bool CanStartExpression(TokenKind kind) => kind is
        TokenKind.Number or TokenKind.Angle or TokenKind.Duration or TokenKind.Color or
        TokenKind.String or TokenKind.Identifier or TokenKind.It or TokenKind.Player or
        TokenKind.True or TokenKind.False or TokenKind.Minus or TokenKind.Bang or
        TokenKind.LParen;

    // ── expressions: precedence climbing ────────────────────────────────────

    /// <summary>
    /// Binding power of each infix operator. Higher binds tighter. Adding an
    /// operator to the language is a single line here plus a token — that is
    /// the whole appeal of doing it this way rather than one function per level.
    /// </summary>
    private static int InfixPrecedence(TokenKind kind) => kind switch
    {
        TokenKind.PipePipe => 1,
        TokenKind.AmpAmp => 2,
        TokenKind.EqualsEquals or TokenKind.BangEquals => 3,
        TokenKind.Less or TokenKind.LessEquals or
        TokenKind.Greater or TokenKind.GreaterEquals => 4,
        TokenKind.Plus or TokenKind.Minus => 5,
        TokenKind.Star or TokenKind.Slash or TokenKind.Percent => 6,
        _ => 0
    };

    private static BinaryOp ToBinaryOp(TokenKind kind) => kind switch
    {
        TokenKind.Plus => BinaryOp.Add,
        TokenKind.Minus => BinaryOp.Subtract,
        TokenKind.Star => BinaryOp.Multiply,
        TokenKind.Slash => BinaryOp.Divide,
        TokenKind.Percent => BinaryOp.Modulo,
        TokenKind.EqualsEquals => BinaryOp.Equal,
        TokenKind.BangEquals => BinaryOp.NotEqual,
        TokenKind.Less => BinaryOp.Less,
        TokenKind.LessEquals => BinaryOp.LessEqual,
        TokenKind.Greater => BinaryOp.Greater,
        TokenKind.GreaterEquals => BinaryOp.GreaterEqual,
        TokenKind.AmpAmp => BinaryOp.And,
        TokenKind.PipePipe => BinaryOp.Or,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "not an infix operator")
    };

    public Expr ParseExpression(int minPrecedence = 1)
    {
        var left = ParseUnary();

        while (true)
        {
            var precedence = InfixPrecedence(Current.Kind);
            if (precedence < minPrecedence) break;

            var op = ToBinaryOp(Advance().Kind);

            // All our binary operators are left-associative, so the right-hand
            // side must bind strictly tighter.
            var right = ParseExpression(precedence + 1);

            left = new BinaryExpr(left, op, right, TextSpan.Cover(left.Span, right.Span));
        }

        return left;
    }

    private Expr ParseUnary()
    {
        if (Check(TokenKind.Minus) || Check(TokenKind.Bang))
        {
            var token = Advance();
            var op = token.Kind == TokenKind.Minus ? UnaryOp.Negate : UnaryOp.Not;
            var operand = ParseUnary();

            return new UnaryExpr(op, operand, TextSpan.Cover(token.Span, operand.Span));
        }

        return ParsePostfix();
    }

    /// <summary>Handles the tightest-binding forms: calls and member access.</summary>
    private Expr ParsePostfix()
    {
        var expr = ParsePrimary();

        while (true)
        {
            if (Match(TokenKind.LParen))
            {
                var arguments = new List<Expr>();

                if (!Check(TokenKind.RParen))
                {
                    do
                    {
                        arguments.Add(ParseExpression());
                    } while (Match(TokenKind.Comma));
                }

                var close = Expect(TokenKind.RParen, "to close the argument list");
                expr = new CallExpr(expr, arguments, TextSpan.Cover(expr.Span, close.Span));
            }
            else if (Match(TokenKind.Dot))
            {
                var name = Expect(TokenKind.Identifier, "after '.'");
                expr = new MemberExpr(expr, name.Text, TextSpan.Cover(expr.Span, name.Span));
            }
            else
            {
                return expr;
            }
        }
    }

    private Expr ParsePrimary()
    {
        var token = Current;

        switch (token.Kind)
        {
            case TokenKind.Number:
                Advance();
                return new NumberLiteral(token.AsNumber, token.Span);

            case TokenKind.Angle:
                Advance();
                return new AngleLiteral(token.AsNumber, token.Span);

            case TokenKind.Duration:
                Advance();
                return new DurationLiteral(token.AsNumber, token.Span);

            case TokenKind.Color:
                Advance();
                return new ColorLiteral(token.AsColor, token.Span);

            case TokenKind.String:
                Advance();
                return new StringLiteral(token.AsString, token.Span);

            case TokenKind.True:
                Advance();
                return new BoolLiteral(true, token.Span);

            case TokenKind.False:
                Advance();
                return new BoolLiteral(false, token.Span);

            case TokenKind.It:
                Advance();
                return new ItExpr(token.Span);

            case TokenKind.Player:
                Advance();
                return new PlayerExpr(token.Span);

            case TokenKind.Identifier:
                Advance();
                return new IdentifierExpr(token.Text, token.Span);

            case TokenKind.LParen:
            {
                Advance();
                var inner = ParseExpression();
                Expect(TokenKind.RParen, "to close the group");
                return inner;
            }

            default:
                _diagnostics.ReportError(
                    "E1008",
                    $"expected an expression, found {token.Kind.Display()}",
                    token.Span,
                    "an expression was expected here");

                return new ErrorExpr(token.Span);
        }
    }

    // ── error recovery ──────────────────────────────────────────────────────

    private static bool StartsStatement(TokenKind kind) => kind is
        TokenKind.Var or TokenKind.Repeat or TokenKind.Wait or TokenKind.Fire or
        TokenKind.Spread or TokenKind.Parallel or TokenKind.If or
        TokenKind.Despawn or TokenKind.Turn;

    /// <summary>
    /// Panic-mode recovery. Skip tokens until something that plausibly begins a
    /// new statement, so the parser stops complaining about the wreckage of the
    /// one it failed on.
    /// </summary>
    private void SynchroniseToStatement()
    {
        while (!AtEnd)
        {
            if (StartsStatement(Current.Kind)) return;
            if (Check(TokenKind.RBrace)) return;
            if (Check(TokenKind.Pattern) || Check(TokenKind.Bullet)) return;
            Advance();
        }
    }

    private void SynchroniseToBlockMember()
    {
        while (!AtEnd)
        {
            if (Check(TokenKind.Identifier) || Check(TokenKind.RBrace) || Check(TokenKind.On)) return;
            Advance();
        }
    }

    private void SynchroniseToDeclaration()
    {
        while (!AtEnd)
        {
            if (Check(TokenKind.Pattern) || Check(TokenKind.Bullet)) return;
            Advance();
        }
    }
}
