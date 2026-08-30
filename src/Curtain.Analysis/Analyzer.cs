using Curtain.Core.Diagnostics;
using Curtain.Core.Syntax;
using Curtain.Core.Text;

namespace Curtain.Analysis;

// The semantic analyser: checks that names exist and types line up.
// Pass 1 collects the pattern and bullet names, pass 2 walks the bodies.
// Nothing throws — problems become diagnostics, so one run reports them all.
public class Analyzer
{
    private readonly DiagnosticBag _diagnostics;

    // The pattern and bullet names in the file. Filled in by pass 1.
    private readonly Dictionary<string, PatternSymbol> _patterns =
        new Dictionary<string, PatternSymbol>();

    private readonly Dictionary<string, BulletSymbol> _bullets =
        new Dictionary<string, BulletSymbol>();

    // The variables visible right now. Swapped as we enter and leave blocks.
    private Scope _scope = new Scope(null);

    // How many `spread` bodies we are currently inside. `it` only means
    // something when this is above zero.
    private int _spreadDepth = 0;

    // Only used to turn an offset into a line number for help text. May be null.
    private readonly SourceText? _source;

    public Analyzer(DiagnosticBag diagnostics)
        : this(diagnostics, null)
    {
    }

    public Analyzer(DiagnosticBag diagnostics, SourceText? source)
    {
        _diagnostics = diagnostics;
        _source = source;
    }

    public AnalysisResult Analyze(CompilationUnit unit)
    {
        CollectDeclarations(unit);

        foreach (Decl declaration in unit.Declarations)
        {
            if (declaration is PatternDecl)
            {
                PatternDecl pattern = (PatternDecl)declaration;

                AnalyzePattern(pattern);
            }
            else if (declaration is BulletDecl)
            {
                BulletDecl bullet = (BulletDecl)declaration;

                AnalyzeBullet(bullet);
            }
        }

        return new AnalysisResult(_patterns, _bullets);
    }

    // Pass 1. Records every top-level name so a pattern can be called before
    // the line it is declared on. Names that appear twice are reported.
    private void CollectDeclarations(CompilationUnit unit)
    {
        foreach (Decl declaration in unit.Declarations)
        {
            if (declaration is PatternDecl)
            {
                PatternDecl pattern = (PatternDecl)declaration;

                if (_patterns.ContainsKey(pattern.Name))
                {
                    ReportDuplicate("pattern", pattern.Name, pattern.NameSpan,
                        _patterns[pattern.Name].DeclaredAt);
                }
                else
                {
                    _patterns.Add(pattern.Name,
                        new PatternSymbol(pattern.Name, pattern, pattern.NameSpan));
                }
            }
            else if (declaration is BulletDecl)
            {
                BulletDecl bullet = (BulletDecl)declaration;

                if (_bullets.ContainsKey(bullet.Name))
                {
                    ReportDuplicate("bullet", bullet.Name, bullet.NameSpan,
                        _bullets[bullet.Name].DeclaredAt);
                }
                else
                {
                    _bullets.Add(bullet.Name,
                        new BulletSymbol(bullet.Name, bullet, bullet.NameSpan));
                }
            }
        }
    }

    private void ReportDuplicate(string kind, string name, TextSpan here, TextSpan first)
    {
        string where;
        if (_source != null)
        {
            where = $"on line {_source.GetLineNumber(first.Start)}";
        }
        else
        {
            where = "earlier in this file";
        }

        _diagnostics.ReportError(
            "E2005",
            $"{kind} '{name}' is declared more than once",
            here,
            "declared again here",
            $"the first '{name}' is {where}; rename one of them");
    }

    // Pass 2.
    private void AnalyzePattern(PatternDecl pattern)
    {
        // Patterns start with a clean slate: nothing carries over.
        _scope = new Scope(null);
        _spreadDepth = 0;

        AnalyzeBlock(pattern.Body);
    }

    private void AnalyzeBullet(BulletDecl bullet)
    {
        _scope = new Scope(null);
        _spreadDepth = 0;

        // The properties on the declaration itself: speed: 150, color: #ffcc00
        CheckProperties(bullet.Properties);

        if (bullet.OnSpawn != null)
        {
            // Inside `on spawn` the bullet's properties act like variables,
            // so declare them up front.
            foreach (string property in BulletProperties.AllNames())
            {
                _scope.TryDeclare(new VariableSymbol(
                    property,
                    BulletProperties.TypeOf(property),
                    bullet.NameSpan));
            }

            AnalyzeBlock(bullet.OnSpawn);
        }
    }

    // Runs a block in its own scope.
    private void AnalyzeBlock(Block block)
    {
        Scope outer = _scope;
        _scope = new Scope(outer);

        foreach (Stmt statement in block.Statements)
        {
            AnalyzeStatement(statement);
        }

        _scope = outer;
    }

    private void AnalyzeStatement(Stmt statement)
    {
        if (statement is VarDecl)
        {
            VarDecl variable = (VarDecl)statement;

            AnalyzeVarDecl(variable);
        }
        else if (statement is AssignStmt)
        {
            AssignStmt assign = (AssignStmt)statement;

            AnalyzeAssign(assign);
        }
        else if (statement is RepeatStmt)
        {
            RepeatStmt repeat = (RepeatStmt)statement;

            AnalyzeRepeat(repeat);
        }
        else if (statement is WaitStmt)
        {
            WaitStmt wait = (WaitStmt)statement;

            AnalyzeWait(wait);
        }
        else if (statement is FireStmt)
        {
            FireStmt fire = (FireStmt)statement;

            AnalyzeFire(fire);
        }
        else if (statement is SpreadStmt)
        {
            SpreadStmt spread = (SpreadStmt)statement;

            AnalyzeSpread(spread);
        }
        else if (statement is ParallelStmt)
        {
            ParallelStmt parallel = (ParallelStmt)statement;

            AnalyzeBlock(parallel.Body);
        }
        else if (statement is IfStmt)
        {
            IfStmt conditional = (IfStmt)statement;

            AnalyzeIf(conditional);
        }
        else if (statement is TurnStmt)
        {
            TurnStmt turn = (TurnStmt)statement;

            AnalyzeTurn(turn);
        }
        else if (statement is CallStmt)
        {
            CallStmt call = (CallStmt)statement;

            AnalyzePatternCall(call);
        }
        // DespawnStmt has nothing to check, and ErrorStmt was already reported.
    }

    private void AnalyzeVarDecl(VarDecl variable)
    {
        CurtainType type = TypeOf(variable.Initialiser);

        bool declared = _scope.TryDeclare(
            new VariableSymbol(variable.Name, type, variable.NameSpan));

        if (!declared)
        {
            VariableSymbol? existing = _scope.LookupLocal(variable.Name);
            TextSpan first;

            if (existing != null)
            {
                first = existing.DeclaredAt;
            }
            else
            {
                first = variable.NameSpan;
            }

            ReportDuplicate("variable", variable.Name, variable.NameSpan, first);
        }
    }

    private void AnalyzeAssign(AssignStmt assign)
    {
        CurtainType valueType = TypeOf(assign.Value);

        // Member targets like `player.x` have nothing to check against yet.
        IdentifierExpr? target = assign.Target as IdentifierExpr;
        if (target == null)
        {
            TypeOf(assign.Target);
            return;
        }

        VariableSymbol? symbol = _scope.Lookup(target.Name);

        if (symbol == null)
        {
            ReportUndefinedName(target.Name, target.Span);
            return;
        }

        // `a += 13deg` on an angle is fine, `a += 13` is not.
        if (symbol.Type != CurtainType.Unknown &&
            valueType != CurtainType.Unknown &&
            symbol.Type != valueType)
        {
            // Scaling by a plain number is the one legal mix: `a *= 2`.
            bool scaling = (assign.Op == AssignOp.Multiply || assign.Op == AssignOp.Divide)
                && valueType == CurtainType.Number
                && (symbol.Type == CurtainType.Angle || symbol.Type == CurtainType.Duration);

            if (!scaling)
            {
                ReportTypeMismatch(symbol.Type, valueType, assign.Value);
            }
        }
    }

    private void AnalyzeRepeat(RepeatStmt repeat)
    {
        CurtainType countType = TypeOf(repeat.Count);

        if (countType != CurtainType.Number && countType != CurtainType.Unknown)
        {
            _diagnostics.ReportError(
                "E2006",
                $"'repeat' needs a number of times, found {countType.Display()}",
                repeat.Count.Span,
                $"this is {countType.Display()}",
                "write a plain count, like 'repeat 12'");
        }

        AnalyzeBlock(repeat.Body);
    }

    private void AnalyzeWait(WaitStmt wait)
    {
        CurtainType type = TypeOf(wait.Duration);

        if (type != CurtainType.Duration && type != CurtainType.Unknown)
        {
            ReportTypeMismatch(CurtainType.Duration, type, wait.Duration);
        }
    }

    private void AnalyzeFire(FireStmt fire)
    {
        // `fire bullet { ... }` is the anonymous form and has no name to check.
        if (fire.BulletType != null && !_bullets.ContainsKey(fire.BulletType))
        {
            string? suggestion = Suggestion.Closest(fire.BulletType, _bullets.Keys);

            string help;

            if (suggestion != null)
            {
                help = $"did you mean '{suggestion}'?";
            }
            else
            {
                help = $"declare it first: bullet {fire.BulletType} {{ ... }}";
            }

            _diagnostics.ReportError(
                "E2002",
                $"no bullet type named '{fire.BulletType}'",
                fire.Span,
                "not declared anywhere in this file",
                help);
        }

        CheckProperties(fire.Properties);
    }

    private void AnalyzeSpread(SpreadStmt spread)
    {
        CurtainType countType = TypeOf(spread.Count);
        if (countType != CurtainType.Number && countType != CurtainType.Unknown)
        {
            _diagnostics.ReportError(
                "E2006",
                $"'spread' needs a number of bullets, found {countType.Display()}",
                spread.Count.Span,
                $"this is {countType.Display()}",
                "write a plain count, like 'spread 7 over 60deg'");
        }

        CurtainType arcType = TypeOf(spread.Arc);
        if (arcType != CurtainType.Angle && arcType != CurtainType.Unknown)
        {
            ReportTypeMismatch(CurtainType.Angle, arcType, spread.Arc);
        }

        CurtainType fromType = TypeOf(spread.From);
        if (fromType != CurtainType.Angle && fromType != CurtainType.Unknown)
        {
            ReportTypeMismatch(CurtainType.Angle, fromType, spread.From);
        }

        // Only inside here does `it` mean anything.
        _spreadDepth = _spreadDepth + 1;
        AnalyzeBlock(spread.Body);
        _spreadDepth = _spreadDepth - 1;
    }

    private void AnalyzeIf(IfStmt conditional)
    {
        CurtainType conditionType = TypeOf(conditional.Condition);

        if (conditionType != CurtainType.Bool && conditionType != CurtainType.Unknown)
        {
            _diagnostics.ReportError(
                "E2010",
                $"'if' needs a true/false test, found {conditionType.Display()}",
                conditional.Condition.Span,
                $"this is {conditionType.Display()}",
                "compare something, like 'if a > 180deg'");
        }

        AnalyzeBlock(conditional.Then);

        if (conditional.Else != null)
        {
            AnalyzeBlock(conditional.Else);
        }
    }

    private void AnalyzeTurn(TurnStmt turn)
    {
        // `turn toward player`: the target is a world reference, nothing to check.
        TypeOf(turn.Target);

        if (turn.Duration != null)
        {
            CurtainType type = TypeOf(turn.Duration);

            if (type != CurtainType.Duration && type != CurtainType.Unknown)
            {
                ReportTypeMismatch(CurtainType.Duration, type, turn.Duration);
            }
        }
    }

    private void AnalyzePatternCall(CallStmt call)
    {
        // As a statement, a call can only be a pattern: `Phase1()`.
        IdentifierExpr? callee = call.Call.Callee as IdentifierExpr;
        if (callee == null)
        {
            _diagnostics.ReportError(
                "E2008",
                "only patterns can be called as a statement",
                call.Span,
                "this is not a pattern name",
                "write the pattern's name, like 'Phase1()'");
            return;
        }

        if (!_patterns.ContainsKey(callee.Name))
        {
            string? suggestion = Suggestion.Closest(callee.Name, _patterns.Keys);

            string help;

            if (suggestion != null)
            {
                help = $"did you mean '{suggestion}'?";
            }
            else
            {
                help = $"declare it first: pattern {callee.Name} {{ ... }}";
            }

            _diagnostics.ReportError(
                "E2008",
                $"no pattern named '{callee.Name}'",
                callee.Span,
                "not declared anywhere in this file",
                help);
        }

        // Patterns take no arguments yet, but still check what is in the brackets.
        foreach (Expr argument in call.Call.Arguments)
        {
            TypeOf(argument);
        }
    }

    // Checks one `{ speed: 120, angle: a }` list: real names, right types.
    private void CheckProperties(IReadOnlyList<PropertyInit> properties)
    {
        List<string> alreadySeen = new List<string>();

        foreach (PropertyInit property in properties)
        {
            CurtainType valueType = TypeOf(property.Value);

            if (!BulletProperties.IsKnown(property.Name))
            {
                string? suggestion = Suggestion.Closest(property.Name, BulletProperties.AllNames());

                string help;

                if (suggestion != null)
                {
                    help = $"did you mean '{suggestion}'?";
                }
                else
                {
                    help = "known properties are: " + string.Join(", ", BulletProperties.AllNames());
                }

                _diagnostics.ReportError(
                    "E2004",
                    $"bullets have no property called '{property.Name}'",
                    property.NameSpan,
                    "unknown property",
                    help);

                continue;
            }

            if (alreadySeen.Contains(property.Name))
            {
                _diagnostics.ReportWarning(
                    "W2011",
                    $"'{property.Name}' is set twice in the same block",
                    property.NameSpan,
                    "this one wins",
                    "delete the earlier one");
            }
            else
            {
                alreadySeen.Add(property.Name);
            }

            CurtainType expected = BulletProperties.TypeOf(property.Name);

            if (valueType != CurtainType.Unknown && valueType != expected)
            {
                ReportTypeMismatch(expected, valueType, property.Value);
            }
        }
    }

    // Works out an expression's type, reporting problems on the way down.
    // Returns Unknown once it has complained, so we do not report twice.
    private CurtainType TypeOf(Expr expression)
    {
        if (expression is NumberLiteral) return CurtainType.Number;
        if (expression is AngleLiteral) return CurtainType.Angle;
        if (expression is DurationLiteral) return CurtainType.Duration;
        if (expression is ColorLiteral) return CurtainType.Color;
        if (expression is StringLiteral) return CurtainType.String;
        if (expression is BoolLiteral) return CurtainType.Bool;
        if (expression is ErrorExpr) return CurtainType.Unknown;

        // `player` is a world reference, not a value you can do sums with.
        if (expression is PlayerExpr) return CurtainType.Unknown;

        if (expression is ItExpr) return TypeOfIt(expression.Span);
        if (expression is IdentifierExpr)
        {
            IdentifierExpr identifier = (IdentifierExpr)expression;

            return TypeOfIdentifier(identifier);
        }

        if (expression is UnaryExpr)
        {
            UnaryExpr unary = (UnaryExpr)expression;

            return TypeOfUnary(unary);
        }

        if (expression is BinaryExpr)
        {
            BinaryExpr binary = (BinaryExpr)expression;

            return TypeOfBinary(binary);
        }

        if (expression is CallExpr)
        {
            CallExpr call = (CallExpr)expression;

            return TypeOfCall(call);
        }

        if (expression is MemberExpr)
        {
            MemberExpr member = (MemberExpr)expression;

            TypeOf(member.Target);
            return CurtainType.Unknown;
        }

        return CurtainType.Unknown;
    }

    private CurtainType TypeOfIt(TextSpan span)
    {
        if (_spreadDepth == 0)
        {
            _diagnostics.ReportError(
                "E2007",
                "'it' can only be used inside a 'spread' body",
                span,
                "there is no spread around this",
                "'it' is the angle of the bullet the spread is currently placing");

            return CurtainType.Unknown;
        }

        // Inside a spread, `it` is the angle of the bullet being placed.
        return CurtainType.Angle;
    }

    private CurtainType TypeOfIdentifier(IdentifierExpr identifier)
    {
        VariableSymbol? symbol = _scope.Lookup(identifier.Name);

        if (symbol == null)
        {
            ReportUndefinedName(identifier.Name, identifier.Span);
            return CurtainType.Unknown;
        }

        return symbol.Type;
    }

    private CurtainType TypeOfUnary(UnaryExpr unary)
    {
        CurtainType operandType = TypeOf(unary.Operand);

        if (operandType == CurtainType.Unknown)
        {
            return CurtainType.Unknown;
        }

        if (unary.Op == UnaryOp.Not)
        {
            if (operandType != CurtainType.Bool)
            {
                ReportTypeMismatch(CurtainType.Bool, operandType, unary.Operand);
                return CurtainType.Unknown;
            }

            return CurtainType.Bool;
        }

        // Negation: -5, -13deg and -0.5s all make sense. -#ff4488 does not.
        if (operandType == CurtainType.Number ||
            operandType == CurtainType.Angle ||
            operandType == CurtainType.Duration)
        {
            return operandType;
        }

        _diagnostics.ReportError(
            "E2009",
            $"cannot negate {operandType.Display()}",
            unary.Span,
            $"this is {operandType.Display()}",
            "only numbers, angles and durations can be negative");

        return CurtainType.Unknown;
    }

    // Angle + Angle = Angle, Angle * Number = Angle, Angle / Angle = Number.
    // Anything else that mixes units is an error. Durations work the same way.
    private CurtainType TypeOfBinary(BinaryExpr binary)
    {
        CurtainType left = TypeOf(binary.Left);
        CurtainType right = TypeOf(binary.Right);

        if (left == CurtainType.Unknown || right == CurtainType.Unknown)
        {
            return CurtainType.Unknown;
        }

        BinaryOp op = binary.Op;

        if (op == BinaryOp.And || op == BinaryOp.Or)
        {
            if (left != CurtainType.Bool)
            {
                ReportTypeMismatch(CurtainType.Bool, left, binary.Left);
                return CurtainType.Unknown;
            }

            if (right != CurtainType.Bool)
            {
                ReportTypeMismatch(CurtainType.Bool, right, binary.Right);
                return CurtainType.Unknown;
            }

            return CurtainType.Bool;
        }

        if (IsComparison(op))
        {
            // Two angles or two numbers, but not one of each.
            if (left != right)
            {
                ReportTypeMismatch(left, right, binary.Right);
                return CurtainType.Unknown;
            }

            return CurtainType.Bool;
        }

        // Arithmetic from here down.

        if (left == right)
        {
            // Careful: dividing two angles cancels the unit.
            // 180deg / 60deg is the plain number 3, not an angle.
            if (op == BinaryOp.Divide &&
                (left == CurtainType.Angle || left == CurtainType.Duration))
            {
                return CurtainType.Number;
            }

            // Two units multiplied together has no meaning here.
            if (op == BinaryOp.Multiply &&
                (left == CurtainType.Angle || left == CurtainType.Duration))
            {
                _diagnostics.ReportError(
                    "E2009",
                    $"cannot multiply {left.Display()} by {right.Display()}",
                    binary.Span,
                    "both sides carry a unit",
                    "multiply by a plain number instead, like 'a * 2'");

                return CurtainType.Unknown;
            }

            if (left == CurtainType.Color || left == CurtainType.String || left == CurtainType.Bool)
            {
                _diagnostics.ReportError(
                    "E2009",
                    $"cannot do arithmetic on {left.Display()}",
                    binary.Span,
                    $"both sides are {left.Display()}",
                    "arithmetic works on numbers, angles and durations");

                return CurtainType.Unknown;
            }

            return left;
        }

        // Mixed types. Scaling by a plain number is the only thing allowed.
        bool scaling = op == BinaryOp.Multiply || op == BinaryOp.Divide;

        if (scaling && right == CurtainType.Number &&
            (left == CurtainType.Angle || left == CurtainType.Duration))
        {
            return left;
        }

        // 2 * 90deg is fine, 2 / 90deg is not.
        if (op == BinaryOp.Multiply && left == CurtainType.Number &&
            (right == CurtainType.Angle || right == CurtainType.Duration))
        {
            return right;
        }

        ReportTypeMismatch(left, right, binary.Right);
        return CurtainType.Unknown;
    }

    private CurtainType TypeOfCall(CallExpr call)
    {
        IdentifierExpr? callee = call.Callee as IdentifierExpr;
        if (callee == null)
        {
            TypeOf(call.Callee);
            return CurtainType.Unknown;
        }

        BuiltinFunction? function = Builtins.Find(callee.Name);

        if (function == null)
        {
            string? suggestion = Suggestion.Closest(callee.Name, Builtins.AllNames());

            string help;

            if (suggestion != null)
            {
                help = $"did you mean '{suggestion}'?";
            }
            else
            {
                help = "built-in functions are: " + string.Join(", ", Builtins.AllNames());
            }

            _diagnostics.ReportError(
                "E2001",
                $"no function named '{callee.Name}'",
                callee.Span,
                "unknown function",
                help);

            foreach (Expr argument in call.Arguments)
            {
                TypeOf(argument);
            }

            return CurtainType.Unknown;
        }

        if (call.Arguments.Count != function.Parameters.Count)
        {
            _diagnostics.ReportError(
                "E2012",
                $"'{function.Name}' takes {function.Parameters.Count} argument(s), "
                    + $"but {call.Arguments.Count} were given",
                call.Span,
                $"{call.Arguments.Count} given here",
                null);
        }

        for (int i = 0; i < call.Arguments.Count; i++)
        {
            CurtainType argumentType = TypeOf(call.Arguments[i]);

            if (i >= function.Parameters.Count)
            {
                continue;
            }

            CurtainType expected = function.Parameters[i];

            // Unknown as a parameter type means this argument is not checked.
            if (expected == CurtainType.Unknown || argumentType == CurtainType.Unknown)
            {
                continue;
            }

            if (argumentType != expected)
            {
                ReportTypeMismatch(expected, argumentType, call.Arguments[i]);
            }
        }

        return function.ReturnType;
    }

    private static bool IsComparison(BinaryOp op)
    {
        return op == BinaryOp.Equal
            || op == BinaryOp.NotEqual
            || op == BinaryOp.Less
            || op == BinaryOp.LessEqual
            || op == BinaryOp.Greater
            || op == BinaryOp.GreaterEqual;
    }

    // The units error: "expected an angle, found a number".
    private void ReportTypeMismatch(CurtainType expected, CurtainType found, Expr expression)
    {
        string label;
        if (found == CurtainType.Number)
        {
            label = "this is a plain number";
        }
        else
        {
            label = $"this is {found.Display()}";
        }

        string? help = null;
        string? expectedSuffix = expected.UnitSuffix();

        if (found == CurtainType.Number && expectedSuffix != null)
        {
            // Usually they just forgot the unit. If it is a literal, quote
            // their own number back at them.
            if (expression is NumberLiteral)
            {
                NumberLiteral literal = (NumberLiteral)expression;

                help = $"did you mean '{FormatNumber(literal.Value)}{expectedSuffix}'?";
            }
            else
            {
                help = $"add the unit, for example '90{expectedSuffix}'";
            }
        }
        else if (expected == CurtainType.Number && found.UnitSuffix() != null)
        {
            help = "remove the unit to make it a plain number";
        }
        else if (expected == CurtainType.Angle && found == CurtainType.Duration)
        {
            help = "angles are written with 'deg' or 'rad', durations with 's' or 'ms'";
        }
        else if (expected == CurtainType.Duration && found == CurtainType.Angle)
        {
            help = "durations are written with 's' or 'ms', angles with 'deg' or 'rad'";
        }

        _diagnostics.ReportError(
            "E2003",
            $"expected {expected.Display()}, found {found.Display()}",
            expression.Span,
            label,
            help);
    }

    // Prints 120 as "120" and 0.5 as "0.5".
    private static string FormatNumber(double value)
    {
        return value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void ReportUndefinedName(string name, TextSpan span)
    {
        List<string> visible = _scope.AllVisibleNames();
        string? suggestion = Suggestion.Closest(name, visible);

        string help;

        if (suggestion != null)
        {
            help = $"did you mean '{suggestion}'?";
        }
        else
        {
            help = $"declare it first: var {name} = 0";
        }

        _diagnostics.ReportError(
            "E2001",
            $"cannot find '{name}' in this scope",
            span,
            "not declared anywhere above this point",
            help);
    }
}
