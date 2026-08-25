using Curtain.Core.Diagnostics;
using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// A hand-written recursive-descent parser, with precedence climbing for
// expressions. It never throws: on an unexpected token it reports a
// diagnostic, emits an Error node, and skips ahead to the next statement.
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

    private Token Current
    {
        get { return Peek(0); }
    }

    private Token Ahead
    {
        get { return Peek(1); }
    }

    private bool AtEnd
    {
        get { return Current.Kind == TokenKind.EndOfFile; }
    }

    private Token Peek(int offset)
    {
        var index = _position + offset;
        return index < _tokens.Count ? _tokens[index] : _tokens[_tokens.Count - 1];
    }

    private Token Advance()
    {
        if (AtEnd) return Current;
        return _tokens[_position++];
    }

    private bool Check(TokenKind kind)
    {
        return Current.Kind == kind;
    }

    private bool Match(TokenKind kind)
    {
        if (!Check(kind)) return false;
        _position++;
        return true;
    }

    // Consumes the expected token, or reports and returns a synthetic one.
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

    // Like Expect, but says whether the token was really there, so the caller
    // can skip the sub-parse the missing keyword introduced.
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

    public CompilationUnit ParseCompilationUnit()
    {
        var declarations = new List<Decl>();
        var start = Current.Span.Start;

        while (!AtEnd)
        {
            var before = _position;
            declarations.Add(ParseDeclaration());

            // Guard against an infinite loop if a sub-parser consumes nothing.
            if (_position == before) Advance();
        }

        return new CompilationUnit(declarations, TextSpan.FromBounds(start, Current.Span.End));
    }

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

    private Stmt ParseStatement()
    {
        switch (Current.Kind)
        {
            case TokenKind.Var: return ParseVarDecl();
            case TokenKind.Repeat: return ParseRepeat();
            case TokenKind.Wait: return ParseWait();
            case TokenKind.Fire: return ParseFire();
            case TokenKind.Spread: return ParseSpread();
            case TokenKind.Parallel: return ParseParallel();
            case TokenKind.If: return ParseIf();
            case TokenKind.Despawn: return ParseDespawn();
            case TokenKind.Turn: return ParseTurn();
            default: return ParseExpressionStatement();
        }
    }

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

        // If the keyword is missing, skip its expression instead of reporting twice.
        Expr arc;
        if (Accept(TokenKind.Over, "after the spread count"))
            arc = ParseExpression();
        else
            arc = new ErrorExpr(Current.Span);

        Expr from;
        if (Accept(TokenKind.From, "after the spread arc"))
            from = ParseExpression();
        else
            from = new ErrorExpr(Current.Span);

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

        Expr target;
        if (Accept(TokenKind.Toward, "after 'turn'"))
            target = ParseExpression();
        else
            target = new ErrorExpr(Current.Span);

        Expr? duration = null;
        if (Match(TokenKind.Over)) duration = ParseExpression();

        var end = (duration ?? target).Span.End;
        return new TurnStmt(target, duration, TextSpan.FromBounds(start, end));
    }

    // Either an assignment (speed = 320, a += 13deg) or a bare call used as a
    // statement (Phase1()).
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

        AssignOp? op;

        switch (Current.Kind)
        {
            case TokenKind.Equals: op = AssignOp.Assign; break;
            case TokenKind.PlusEquals: op = AssignOp.Add; break;
            case TokenKind.MinusEquals: op = AssignOp.Subtract; break;
            case TokenKind.StarEquals: op = AssignOp.Multiply; break;
            case TokenKind.SlashEquals: op = AssignOp.Divide; break;
            default: op = null; break;
        }

        if (op.HasValue)
        {
            Advance();
            var value = ParseExpression();
            Match(TokenKind.Semicolon);

            var assignable = target is IdentifierExpr || target is MemberExpr;

            if (!assignable)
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

    private static bool CanStartExpression(TokenKind kind)
    {
        switch (kind)
        {
            case TokenKind.Number:
            case TokenKind.Angle:
            case TokenKind.Duration:
            case TokenKind.Color:
            case TokenKind.String:
            case TokenKind.Identifier:
            case TokenKind.It:
            case TokenKind.Player:
            case TokenKind.True:
            case TokenKind.False:
            case TokenKind.Minus:
            case TokenKind.Bang:
            case TokenKind.LParen:
                return true;
            default:
                return false;
        }
    }

    // Binding power of each infix operator. Higher binds tighter; 0 means not infix.
    private static int InfixPrecedence(TokenKind kind)
    {
        switch (kind)
        {
            case TokenKind.PipePipe:
                return 1;
            case TokenKind.AmpAmp:
                return 2;
            case TokenKind.EqualsEquals:
            case TokenKind.BangEquals:
                return 3;
            case TokenKind.Less:
            case TokenKind.LessEquals:
            case TokenKind.Greater:
            case TokenKind.GreaterEquals:
                return 4;
            case TokenKind.Plus:
            case TokenKind.Minus:
                return 5;
            case TokenKind.Star:
            case TokenKind.Slash:
            case TokenKind.Percent:
                return 6;
            default:
                return 0;
        }
    }

    private static BinaryOp ToBinaryOp(TokenKind kind)
    {
        switch (kind)
        {
            case TokenKind.Plus: return BinaryOp.Add;
            case TokenKind.Minus: return BinaryOp.Subtract;
            case TokenKind.Star: return BinaryOp.Multiply;
            case TokenKind.Slash: return BinaryOp.Divide;
            case TokenKind.Percent: return BinaryOp.Modulo;
            case TokenKind.EqualsEquals: return BinaryOp.Equal;
            case TokenKind.BangEquals: return BinaryOp.NotEqual;
            case TokenKind.Less: return BinaryOp.Less;
            case TokenKind.LessEquals: return BinaryOp.LessEqual;
            case TokenKind.Greater: return BinaryOp.Greater;
            case TokenKind.GreaterEquals: return BinaryOp.GreaterEqual;
            case TokenKind.AmpAmp: return BinaryOp.And;
            case TokenKind.PipePipe: return BinaryOp.Or;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "not an infix operator");
        }
    }

    public Expr ParseExpression(int minPrecedence = 1)
    {
        var left = ParseUnary();

        while (true)
        {
            var precedence = InfixPrecedence(Current.Kind);
            if (precedence < minPrecedence) break;

            var op = ToBinaryOp(Advance().Kind);

            // All operators are left-associative, so the right side binds tighter.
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

    // The tightest-binding forms: calls and member access.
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

    private static bool StartsStatement(TokenKind kind)
    {
        switch (kind)
        {
            case TokenKind.Var:
            case TokenKind.Repeat:
            case TokenKind.Wait:
            case TokenKind.Fire:
            case TokenKind.Spread:
            case TokenKind.Parallel:
            case TokenKind.If:
            case TokenKind.Despawn:
            case TokenKind.Turn:
                return true;
            default:
                return false;
        }
    }

    // Panic-mode recovery: skip ahead to something that could start a statement.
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
