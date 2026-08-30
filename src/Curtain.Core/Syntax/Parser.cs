using Curtain.Core.Diagnostics;
using Curtain.Core.Text;

namespace Curtain.Core.Syntax;

// A hand-written recursive-descent parser, with precedence climbing for
// expressions. It never throws: on an unexpected token it reports a
// diagnostic, emits an Error node, and skips ahead to the next statement.
public class Parser
{
    private List<Token> _tokens;
    private DiagnosticBag _diagnostics;
    private int _position;

    public Parser(List<Token> tokens, DiagnosticBag diagnostics)
    {
        _tokens = tokens;
        _diagnostics = diagnostics;
        _position = 0;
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

    // Past the end we keep handing back the last token, which is end-of-file,
    // so callers never have to check for running off the list.
    private Token Peek(int offset)
    {
        int index = _position + offset;

        if (index < _tokens.Count)
        {
            return _tokens[index];
        }

        return _tokens[_tokens.Count - 1];
    }

    private Token Advance()
    {
        if (AtEnd)
        {
            return Current;
        }

        Token token = _tokens[_position];
        _position = _position + 1;

        return token;
    }

    private bool Check(TokenKind kind)
    {
        return Current.Kind == kind;
    }

    private bool Match(TokenKind kind)
    {
        if (!Check(kind))
        {
            return false;
        }

        _position = _position + 1;
        return true;
    }

    private Token Expect(TokenKind kind)
    {
        return Expect(kind, null);
    }

    // Consumes the expected token, or reports and returns a synthetic one.
    private Token Expect(TokenKind kind, string? context)
    {
        if (Check(kind))
        {
            return Advance();
        }

        ReportExpected(kind, context);

        return new Token(kind, new TextSpan(Current.Span.Start, 0), string.Empty);
    }

    private bool Accept(TokenKind kind)
    {
        return Accept(kind, null);
    }

    // Like Expect, but says whether the token was really there, so the caller
    // can skip the sub-parse the missing keyword introduced.
    private bool Accept(TokenKind kind, string? context)
    {
        if (Match(kind))
        {
            return true;
        }

        ReportExpected(kind, context);
        return false;
    }

    private void ReportExpected(TokenKind kind, string? context)
    {
        string where;

        if (context == null)
        {
            where = string.Empty;
        }
        else
        {
            where = " " + context;
        }

        _diagnostics.ReportError(
            "E1001",
            $"expected {kind.Display()}{where}, found {Current.Kind.Display()}",
            Current.Span,
            $"expected {kind.Display()} here");
    }

    public CompilationUnit ParseCompilationUnit()
    {
        List<Decl> declarations = new List<Decl>();
        int start = Current.Span.Start;

        while (!AtEnd)
        {
            int before = _position;
            declarations.Add(ParseDeclaration());

            // Guard against an infinite loop if a sub-parser consumes nothing.
            if (_position == before)
            {
                Advance();
            }
        }

        return new CompilationUnit(declarations, TextSpan.FromBounds(start, Current.Span.End));
    }

    private Decl ParseDeclaration()
    {
        if (Check(TokenKind.Pattern))
        {
            return ParsePatternDecl();
        }

        if (Check(TokenKind.Bullet))
        {
            return ParseBulletDecl();
        }

        _diagnostics.ReportError(
            "E1002",
            $"expected a declaration, found {Current.Kind.Display()}",
            Current.Span,
            "only 'pattern' and 'bullet' can appear at the top level",
            "did you mean to put this inside a 'pattern' block?");

        TextSpan span = Current.Span;
        SynchroniseToDeclaration();

        return new ErrorDecl(span);
    }

    private Decl ParsePatternDecl()
    {
        int start = Advance().Span.Start;                    // 'pattern'
        Token name = Expect(TokenKind.Identifier, "after 'pattern'");
        Block body = ParseBlock();

        return new PatternDecl(name.Text, body, name.Span,
            TextSpan.FromBounds(start, body.Span.End));
    }

    private Decl ParseBulletDecl()
    {
        int start = Advance().Span.Start;                    // 'bullet'
        Token name = Expect(TokenKind.Identifier, "after 'bullet'");

        Expect(TokenKind.LBrace, "to open the bullet body");

        List<PropertyInit> properties = new List<PropertyInit>();
        Block? onSpawn = null;

        while (!Check(TokenKind.RBrace) && !AtEnd)
        {
            int before = _position;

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

            if (_position == before)
            {
                Advance();
            }
        }

        int end = Expect(TokenKind.RBrace, "to close the bullet body").Span.End;

        return new BulletDecl(name.Text, properties, onSpawn, name.Span,
            TextSpan.FromBounds(start, end));
    }

    private PropertyInit ParsePropertyInit()
    {
        Token name = Expect(TokenKind.Identifier);
        Expect(TokenKind.Colon, $"after property '{name.Text}'");
        Expr value = ParseExpression();

        return new PropertyInit(name.Text, value, name.Span,
            TextSpan.Cover(name.Span, value.Span));
    }

    private Block ParseBlock()
    {
        Token open = Expect(TokenKind.LBrace);
        List<Stmt> statements = new List<Stmt>();

        while (!Check(TokenKind.RBrace) && !AtEnd)
        {
            int before = _position;
            statements.Add(ParseStatement());

            if (_position == before)
            {
                Advance();
            }
        }

        Token close = Expect(TokenKind.RBrace, "to close this block");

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
        int start = Advance().Span.Start;                    // 'var'
        Token name = Expect(TokenKind.Identifier, "after 'var'");
        Expect(TokenKind.Equals, $"after '{name.Text}'");
        Expr init = ParseExpression();
        Match(TokenKind.Semicolon);

        return new VarDecl(name.Text, init, name.Span,
            TextSpan.FromBounds(start, init.Span.End));
    }

    private Stmt ParseRepeat()
    {
        int start = Advance().Span.Start;                    // 'repeat'
        Expr count = ParseExpression();
        Block body = ParseBlock();

        return new RepeatStmt(count, body, TextSpan.FromBounds(start, body.Span.End));
    }

    private Stmt ParseWait()
    {
        int start = Advance().Span.Start;                    // 'wait'
        Expr duration = ParseExpression();
        Match(TokenKind.Semicolon);

        return new WaitStmt(duration, TextSpan.FromBounds(start, duration.Span.End));
    }

    private Stmt ParseFire()
    {
        int start = Advance().Span.Start;                    // 'fire'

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

        List<PropertyInit> properties = new List<PropertyInit>();
        int end = Current.Span.Start;

        if (Check(TokenKind.LBrace))
        {
            Advance();

            while (!Check(TokenKind.RBrace) && !AtEnd)
            {
                int before = _position;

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

                if (_position == before)
                {
                    Advance();
                }
            }

            end = Expect(TokenKind.RBrace, "to close the fire block").Span.End;
        }

        return new FireStmt(bulletType, properties, TextSpan.FromBounds(start, end));
    }

    private Stmt ParseSpread()
    {
        int start = Advance().Span.Start;                    // 'spread'

        Expr count = ParseExpression();

        // If the keyword is missing, skip its expression instead of reporting twice.
        Expr arc;

        if (Accept(TokenKind.Over, "after the spread count"))
        {
            arc = ParseExpression();
        }
        else
        {
            arc = new ErrorExpr(Current.Span);
        }

        Expr from;

        if (Accept(TokenKind.From, "after the spread arc"))
        {
            from = ParseExpression();
        }
        else
        {
            from = new ErrorExpr(Current.Span);
        }

        Block body = ParseBlock();

        return new SpreadStmt(count, arc, from, body, TextSpan.FromBounds(start, body.Span.End));
    }

    private Stmt ParseParallel()
    {
        int start = Advance().Span.Start;                    // 'parallel'
        Block body = ParseBlock();

        return new ParallelStmt(body, TextSpan.FromBounds(start, body.Span.End));
    }

    private Stmt ParseIf()
    {
        int start = Advance().Span.Start;                    // 'if'
        Expr condition = ParseExpression();
        Block thenBlock = ParseBlock();

        Block? elseBlock = null;

        if (Match(TokenKind.Else))
        {
            elseBlock = ParseBlock();
        }

        // The statement ends wherever the last block ended.
        int end;

        if (elseBlock != null)
        {
            end = elseBlock.Span.End;
        }
        else
        {
            end = thenBlock.Span.End;
        }

        return new IfStmt(condition, thenBlock, elseBlock, TextSpan.FromBounds(start, end));
    }

    private Stmt ParseDespawn()
    {
        Token token = Advance();
        Match(TokenKind.Semicolon);

        return new DespawnStmt(token.Span);
    }

    private Stmt ParseTurn()
    {
        int start = Advance().Span.Start;                    // 'turn'

        Expr target;

        if (Accept(TokenKind.Toward, "after 'turn'"))
        {
            target = ParseExpression();
        }
        else
        {
            target = new ErrorExpr(Current.Span);
        }

        Expr? duration = null;

        if (Match(TokenKind.Over))
        {
            duration = ParseExpression();
        }

        int end;

        if (duration != null)
        {
            end = duration.Span.End;
        }
        else
        {
            end = target.Span.End;
        }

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

            TextSpan badSpan = Current.Span;
            SynchroniseToStatement();

            return new ErrorStmt(badSpan);
        }

        Expr target = ParseExpression();

        AssignOp op = AssignOp.Assign;
        bool isAssignment = true;

        switch (Current.Kind)
        {
            case TokenKind.Equals: op = AssignOp.Assign; break;
            case TokenKind.PlusEquals: op = AssignOp.Add; break;
            case TokenKind.MinusEquals: op = AssignOp.Subtract; break;
            case TokenKind.StarEquals: op = AssignOp.Multiply; break;
            case TokenKind.SlashEquals: op = AssignOp.Divide; break;
            default: isAssignment = false; break;
        }

        if (isAssignment)
        {
            Advance();
            Expr value = ParseExpression();
            Match(TokenKind.Semicolon);

            bool assignable = target is IdentifierExpr || target is MemberExpr;

            if (!assignable)
            {
                _diagnostics.ReportError(
                    "E1006",
                    "this expression cannot be assigned to",
                    target.Span,
                    "only names and properties can be assigned",
                    "assignment targets look like 'speed' or 'player.x'");
            }

            return new AssignStmt(target, op, value, TextSpan.Cover(target.Span, value.Span));
        }

        Match(TokenKind.Semicolon);

        if (target is CallExpr)
        {
            CallExpr call = (CallExpr)target;
            return new CallStmt(call, call.Span);
        }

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
                throw new ArgumentOutOfRangeException("kind", kind, "not an infix operator");
        }
    }

    public Expr ParseExpression()
    {
        return ParseExpression(1);
    }

    // Precedence climbing: keep taking operators that bind at least as tightly
    // as the caller allows, and recurse for the right-hand side.
    public Expr ParseExpression(int minPrecedence)
    {
        Expr left = ParseUnary();

        while (true)
        {
            int precedence = InfixPrecedence(Current.Kind);

            if (precedence < minPrecedence)
            {
                break;
            }

            BinaryOp op = ToBinaryOp(Advance().Kind);

            // All operators are left-associative, so the right side binds tighter.
            Expr right = ParseExpression(precedence + 1);

            left = new BinaryExpr(left, op, right, TextSpan.Cover(left.Span, right.Span));
        }

        return left;
    }

    private Expr ParseUnary()
    {
        if (Check(TokenKind.Minus) || Check(TokenKind.Bang))
        {
            Token token = Advance();

            UnaryOp op;

            if (token.Kind == TokenKind.Minus)
            {
                op = UnaryOp.Negate;
            }
            else
            {
                op = UnaryOp.Not;
            }

            Expr operand = ParseUnary();

            return new UnaryExpr(op, operand, TextSpan.Cover(token.Span, operand.Span));
        }

        return ParsePostfix();
    }

    // The tightest-binding forms: calls and member access.
    private Expr ParsePostfix()
    {
        Expr expr = ParsePrimary();

        while (true)
        {
            if (Match(TokenKind.LParen))
            {
                List<Expr> arguments = new List<Expr>();

                if (!Check(TokenKind.RParen))
                {
                    do
                    {
                        arguments.Add(ParseExpression());
                    }
                    while (Match(TokenKind.Comma));
                }

                Token close = Expect(TokenKind.RParen, "to close the argument list");
                expr = new CallExpr(expr, arguments, TextSpan.Cover(expr.Span, close.Span));
            }
            else if (Match(TokenKind.Dot))
            {
                Token name = Expect(TokenKind.Identifier, "after '.'");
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
        Token token = Current;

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
                Advance();
                Expr inner = ParseExpression();
                Expect(TokenKind.RParen, "to close the group");
                return inner;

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
            if (StartsStatement(Current.Kind))
            {
                return;
            }

            if (Check(TokenKind.RBrace))
            {
                return;
            }

            if (Check(TokenKind.Pattern) || Check(TokenKind.Bullet))
            {
                return;
            }

            Advance();
        }
    }

    private void SynchroniseToBlockMember()
    {
        while (!AtEnd)
        {
            if (Check(TokenKind.Identifier) || Check(TokenKind.RBrace) || Check(TokenKind.On))
            {
                return;
            }

            Advance();
        }
    }

    private void SynchroniseToDeclaration()
    {
        while (!AtEnd)
        {
            if (Check(TokenKind.Pattern) || Check(TokenKind.Bullet))
            {
                return;
            }

            Advance();
        }
    }
}
