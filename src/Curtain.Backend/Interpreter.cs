using Curtain.Analysis;
using Curtain.Core.Syntax;

namespace Curtain.Backend;

// The tree-walking interpreter: walks the AST and does what each node says.
// Every block runs as a C# iterator that yields how long it wants to wait, so a
// script can stop part-way through while everything else keeps going. The
// scheduler below decides who to resume and when.
public class Interpreter : IBackend
{
    // One frame at 60fps. Everything advances in steps of this.
    public const double FrameSeconds = 1.0 / 60.0;

    // Safety nets, so a bad program stops with a message instead of hanging.
    private const int MaxCallDepth = 64;
    private const int MaxBullets = 100000;
    private const int MaxResumesPerFrame = 100000;

    // Times drift because doubles are added up thousands of times: six frames
    // of 1/60 comes out as 0.09999999999999999, not 0.1. Without this slack a
    // `wait 0.1s` would miss its frame and the pattern would lag.
    private const double TimeSlack = 0.000001;

    private readonly AnalysisResult _program;
    private readonly World _world;
    private readonly Random _random;

    private readonly List<Fiber> _fibers = new List<Fiber>();

    // Fibers created part-way through resuming the list. Parked here and
    // folded in later so nothing is added to a list being walked.
    private readonly List<Fiber> _newFibers = new List<Fiber>();

    private RunResult _result = new RunResult();

    // Recording every bullet's flight costs memory, so it is off by default.
    private bool _recordTracks = false;

    public string Name
    {
        get { return "tree-walker"; }
    }

    public World World
    {
        get { return _world; }
    }

    public Interpreter(AnalysisResult program, World world, int randomSeed = 20260817)
    {
        _program = program;
        _world = world;
        _random = new Random(randomSeed);
    }

    // --- the scheduler ---

    // Runs one pattern for at most `seconds` of game time.
    public RunResult Run(string patternName, double seconds)
    {
        return Run(patternName, seconds, false);
    }

    // `recordTracks` remembers where every bullet went.
    public RunResult Run(string patternName, double seconds, bool recordTracks)
    {
        _recordTracks = recordTracks;
        _result = new RunResult();
        _fibers.Clear();
        _newFibers.Clear();

        PatternSymbol? pattern;
        if (!_program.Patterns.TryGetValue(patternName, out pattern))
        {
            _result.Errors.Add($"no pattern named '{patternName}'");
            return _result;
        }

        StartPatternFiber(pattern);
        FoldInNewFibers();

        while (_world.Time < seconds)
        {
            ResumeDueFibers();

            _world.Advance(FrameSeconds);
            _result.FramesRun = _result.FramesRun + 1;

            int alive = _world.CountAlive();
            if (alive > _result.PeakBullets)
            {
                _result.PeakBullets = alive;
            }

            // Nothing left to run and nothing on screen, so the pattern is over.
            if (AllFibersFinished() && alive == 0)
            {
                _result.FinishedNaturally = true;
                break;
            }

            if (_result.Errors.Count > 0)
            {
                break;
            }
        }

        _result.ElapsedSeconds = _world.Time;
        _result.BulletsAliveAtEnd = _world.CountAlive();

        return _result;
    }

    // Resumes every fiber whose wake-up time has arrived. Loops until nothing
    // more is due, since resuming a fiber can create new ones for this frame.
    private void ResumeDueFibers()
    {
        int resumes = 0;
        bool didSomething = true;

        while (didSomething)
        {
            didSomething = false;

            for (int i = 0; i < _fibers.Count; i++)
            {
                Fiber fiber = _fibers[i];

                if (fiber.Finished)
                {
                    continue;
                }

                // `despawn` stopped it, or the bullet it belonged to is gone.
                if (!fiber.Running || (fiber.Self != null && !fiber.Self.IsAlive))
                {
                    fiber.Finished = true;
                    continue;
                }

                if (fiber.WakeAt > _world.Time + TimeSlack)
                {
                    continue;
                }

                fiber.Advance(_world.Time);
                didSomething = true;

                resumes = resumes + 1;
                if (resumes > MaxResumesPerFrame)
                {
                    _result.Errors.Add(
                        "a script never stopped to wait — is there a 'repeat' with no 'wait' inside it?");
                    return;
                }
            }

            if (_newFibers.Count > 0)
            {
                FoldInNewFibers();
                didSomething = true;
            }
        }

        RemoveFinishedFibers();
    }

    private void FoldInNewFibers()
    {
        foreach (Fiber fiber in _newFibers)
        {
            _fibers.Add(fiber);
        }

        _newFibers.Clear();
    }

    private void RemoveFinishedFibers()
    {
        for (int i = _fibers.Count - 1; i >= 0; i--)
        {
            if (_fibers[i].Finished)
            {
                _fibers.RemoveAt(i);
            }
        }
    }

    private bool AllFibersFinished()
    {
        foreach (Fiber fiber in _fibers)
        {
            if (!fiber.Finished)
            {
                return false;
            }
        }

        return true;
    }

    private Fiber StartPatternFiber(PatternSymbol pattern)
    {
        // The fiber is built empty and its Steps filled in on the next line:
        // the enumerator needs the fiber and the fiber needs the enumerator.
        Fiber fiber = new Fiber(_world.Time, null);

        RuntimeScope scope = new RuntimeScope(null);
        fiber.Steps = ExecuteBlock(pattern.Declaration.Body, scope, fiber, 0).GetEnumerator();

        _newFibers.Add(fiber);
        return fiber;
    }

    private Fiber StartBulletFiber(BulletDecl declaration, Bullet bullet)
    {
        Fiber fiber = new Fiber(_world.Time, bullet);

        RuntimeScope scope = new RuntimeScope(null);
        fiber.Steps = ExecuteBlock(declaration.OnSpawn!, scope, fiber, 0).GetEnumerator();

        _newFibers.Add(fiber);
        return fiber;
    }

    // --- statements ---

    private IEnumerable<double> ExecuteBlock(Block block, RuntimeScope outer, Fiber fiber, int depth)
    {
        RuntimeScope scope = new RuntimeScope(outer);

        foreach (Stmt statement in block.Statements)
        {
            if (!fiber.Running)
            {
                yield break;
            }

            foreach (double wait in ExecuteStatement(statement, scope, fiber, depth))
            {
                yield return wait;
            }
        }
    }

    private IEnumerable<double> ExecuteStatement(Stmt statement, RuntimeScope scope, Fiber fiber, int depth)
    {
        if (statement is VarDecl)
        {
            VarDecl variable = (VarDecl)statement;

            scope.Declare(variable.Name, Evaluate(variable.Initialiser, scope, fiber));
        }
        else if (statement is AssignStmt)
        {
            AssignStmt assign = (AssignStmt)statement;

            ExecuteAssign(assign, scope, fiber);
        }
        else if (statement is WaitStmt)
        {
            WaitStmt wait = (WaitStmt)statement;

            Value duration = Evaluate(wait.Duration, scope, fiber);
            yield return duration.Number;
        }
        else if (statement is FireStmt)
        {
            FireStmt fire = (FireStmt)statement;

            ExecuteFire(fire, scope, fiber);
        }
        else if (statement is DespawnStmt)
        {
            fiber.Running = false;

            if (fiber.Self != null)
            {
                fiber.Self.IsAlive = false;
            }
        }
        else if (statement is RepeatStmt)
        {
            RepeatStmt repeat = (RepeatStmt)statement;

            foreach (double pause in ExecuteRepeat(repeat, scope, fiber, depth))
            {
                yield return pause;
            }
        }
        else if (statement is SpreadStmt)
        {
            SpreadStmt spread = (SpreadStmt)statement;

            foreach (double pause in ExecuteSpread(spread, scope, fiber, depth))
            {
                yield return pause;
            }
        }
        else if (statement is IfStmt)
        {
            IfStmt conditional = (IfStmt)statement;

            foreach (double pause in ExecuteIf(conditional, scope, fiber, depth))
            {
                yield return pause;
            }
        }
        else if (statement is ParallelStmt)
        {
            ParallelStmt parallel = (ParallelStmt)statement;

            foreach (double pause in ExecuteParallel(parallel, scope, fiber, depth))
            {
                yield return pause;
            }
        }
        else if (statement is TurnStmt)
        {
            TurnStmt turn = (TurnStmt)statement;

            foreach (double pause in ExecuteTurn(turn, scope, fiber))
            {
                yield return pause;
            }
        }
        else if (statement is CallStmt)
        {
            CallStmt call = (CallStmt)statement;

            foreach (double pause in ExecutePatternCall(call, fiber, depth))
            {
                yield return pause;
            }
        }
    }

    private IEnumerable<double> ExecuteRepeat(RepeatStmt repeat, RuntimeScope scope, Fiber fiber, int depth)
    {
        Value count = Evaluate(repeat.Count, scope, fiber);
        int times = (int)Math.Round(count.Number);

        for (int i = 0; i < times; i++)
        {
            if (!fiber.Running)
            {
                yield break;
            }

            foreach (double pause in ExecuteBlock(repeat.Body, scope, fiber, depth))
            {
                yield return pause;
            }
        }
    }

    // `spread 7 over 60deg from angle_to(player) { ... }`
    // Places `count` bullets evenly across an arc centred on `from` and runs
    // the body once per bullet with `it` bound to that bullet's angle.
    private IEnumerable<double> ExecuteSpread(SpreadStmt spread, RuntimeScope scope, Fiber fiber, int depth)
    {
        int count = (int)Math.Round(Evaluate(spread.Count, scope, fiber).Number);
        double arc = Evaluate(spread.Arc, scope, fiber).Number;
        double from = Evaluate(spread.From, scope, fiber).Number;

        if (count <= 0)
        {
            yield break;
        }

        for (int i = 0; i < count; i++)
        {
            if (!fiber.Running)
            {
                yield break;
            }

            double angle = BulletRuntime.SpreadAngle(count, arc, from, i);

            RuntimeScope spreadScope = new RuntimeScope(scope);
            spreadScope.Declare("it", Value.FromAngle(angle));

            foreach (double pause in ExecuteBlock(spread.Body, spreadScope, fiber, depth))
            {
                yield return pause;
            }
        }
    }

    private IEnumerable<double> ExecuteIf(IfStmt conditional, RuntimeScope scope, Fiber fiber, int depth)
    {
        Value test = Evaluate(conditional.Condition, scope, fiber);

        if (test.Bool)
        {
            foreach (double pause in ExecuteBlock(conditional.Then, scope, fiber, depth))
            {
                yield return pause;
            }
        }
        else if (conditional.Else != null)
        {
            foreach (double pause in ExecuteBlock(conditional.Else, scope, fiber, depth))
            {
                yield return pause;
            }
        }
    }

    // `parallel { Phase1() Phase2() }`
    // Each statement becomes its own fiber so they interleave, and this one
    // waits until all of them have finished.
    private IEnumerable<double> ExecuteParallel(ParallelStmt parallel, RuntimeScope scope, Fiber fiber, int depth)
    {
        List<Fiber> children = new List<Fiber>();

        foreach (Stmt statement in parallel.Body.Statements)
        {
            Fiber child = new Fiber(_world.Time, fiber.Self);

            RuntimeScope childScope = new RuntimeScope(scope);
            child.Steps = ExecuteStatement(statement, childScope, child, depth).GetEnumerator();

            _newFibers.Add(child);
            children.Add(child);
        }

        while (AnyStillRunning(children) && fiber.Running)
        {
            yield return FrameSeconds;
        }
    }

    private static bool AnyStillRunning(List<Fiber> fibers)
    {
        foreach (Fiber fiber in fibers)
        {
            if (!fiber.Finished)
            {
                return true;
            }
        }

        return false;
    }

    // `turn toward player over 0.5s`. With no `over` the bullet snaps round;
    // with one it turns a slice of the way each frame.
    private IEnumerable<double> ExecuteTurn(TurnStmt turn, RuntimeScope scope, Fiber fiber)
    {
        Bullet? self = fiber.Self;

        if (self == null)
        {
            // `turn` outside a bullet has nothing to turn.
            yield break;
        }

        double target = _world.AngleToPlayer(self.X, self.Y);

        if (turn.Duration == null)
        {
            self.Angle = target;
            self.RecordCourse(_world.Time);
            yield break;
        }

        double duration = Evaluate(turn.Duration, scope, fiber).Number;

        if (duration <= 0.0)
        {
            self.Angle = target;
            self.RecordCourse(_world.Time);
            yield break;
        }

        double start = self.Angle;
        double sweep = BulletRuntime.ShortestTurn(start, target);
        double elapsed = 0.0;

        while (elapsed < duration && fiber.Running && self.IsAlive)
        {
            yield return FrameSeconds;

            elapsed = elapsed + FrameSeconds;

            double howFar = elapsed / duration;
            if (howFar > 1.0)
            {
                howFar = 1.0;
            }

            self.Angle = World.Normalise(start + sweep * howFar);
            self.RecordCourse(_world.Time);
        }
    }

    // `Phase1()` runs the other pattern's body on this same fiber, so it
    // happens in sequence. Use `parallel` to run things alongside.
    private IEnumerable<double> ExecutePatternCall(CallStmt call, Fiber fiber, int depth)
    {
        if (depth >= MaxCallDepth)
        {
            _result.Errors.Add(
                $"pattern calls nested more than {MaxCallDepth} deep — is a pattern calling itself?");

            fiber.Running = false;
            yield break;
        }

        IdentifierExpr? callee = call.Call.Callee as IdentifierExpr;

        if (callee == null)
        {
            yield break;
        }

        PatternSymbol? pattern;
        if (!_program.Patterns.TryGetValue(callee.Name, out pattern))
        {
            yield break;
        }

        RuntimeScope scope = new RuntimeScope(null);

        foreach (double pause in ExecuteBlock(pattern.Declaration.Body, scope, fiber, depth + 1))
        {
            yield return pause;
        }
    }

    private void ExecuteAssign(AssignStmt assign, RuntimeScope scope, Fiber fiber)
    {
        // `player.x = ...` parses but has nothing behind it yet.
        IdentifierExpr? target = assign.Target as IdentifierExpr;

        if (target == null)
        {
            return;
        }

        Value right = Evaluate(assign.Value, scope, fiber);
        Value current = ReadName(target.Name, scope, fiber);

        Value newValue;

        if (assign.Op == AssignOp.Assign)
        {
            newValue = right;
        }
        else
        {
            BinaryOp op;
            switch (assign.Op)
            {
                case AssignOp.Add: op = BinaryOp.Add; break;
                case AssignOp.Subtract: op = BinaryOp.Subtract; break;
                case AssignOp.Multiply: op = BinaryOp.Multiply; break;
                default: op = BinaryOp.Divide; break;
            }

            newValue = Arithmetic(current, op, right);
        }

        WriteName(target.Name, newValue, scope, fiber);
    }

    private void ExecuteFire(FireStmt fire, RuntimeScope scope, Fiber fiber)
    {
        if (_world.Bullets.Count >= MaxBullets)
        {
            if (_result.Errors.Count == 0)
            {
                _result.Errors.Add($"more than {MaxBullets} bullets alive at once — stopping");
            }

            return;
        }

        Bullet bullet = new Bullet();

        // A bullet fired by another bullet comes out of that bullet, one fired
        // by a pattern comes out of the boss.
        if (fiber.Self != null)
        {
            bullet.X = fiber.Self.X;
            bullet.Y = fiber.Self.Y;
        }
        else
        {
            bullet.X = _world.SourceX;
            bullet.Y = _world.SourceY;
        }

        BulletDecl? declaration = null;

        // A named type's defaults go on first, then the properties on the
        // `fire` override them.
        if (fire.BulletType != null)
        {
            BulletSymbol? symbol;
            if (_program.Bullets.TryGetValue(fire.BulletType, out symbol))
            {
                declaration = symbol.Declaration;
                bullet.TypeName = fire.BulletType;

                ApplyProperties(bullet, declaration.Properties, scope, fiber);
            }
        }

        ApplyProperties(bullet, fire.Properties, scope, fiber);

        _world.Bullets.Add(bullet);

        string typeName = bullet.TypeName ?? "bullet";
        _result.Spawns.Add(new SpawnEvent(_world.Time, typeName, bullet));

        if (_recordTracks)
        {
            bullet.Track = new BulletTrack(typeName, bullet.Color.ToString(), bullet.Radius);
            bullet.RecordCourse(_world.Time);

            _result.Tracks.Add(bullet.Track);
        }

        // A bullet with an `on spawn` block gets its own script.
        if (declaration != null && declaration.OnSpawn != null)
        {
            StartBulletFiber(declaration, bullet);
        }
    }

    private void ApplyProperties(
        Bullet bullet, IReadOnlyList<PropertyInit> properties, RuntimeScope scope, Fiber fiber)
    {
        foreach (PropertyInit property in properties)
        {
            Value value = Evaluate(property.Value, scope, fiber);
            BulletRuntime.SetProperty(bullet, property.Name, value);
        }
    }

    // Inside `on spawn`, `speed` means the bullet's own speed, so the bullet
    // is checked before the scope.
    private Value ReadName(string name, RuntimeScope scope, Fiber fiber)
    {
        if (fiber.Self != null)
        {
            Value? property = BulletRuntime.GetProperty(fiber.Self, name);
            if (property.HasValue)
            {
                return property.Value;
            }
        }

        Value? found = scope.Lookup(name);

        if (found.HasValue)
        {
            return found.Value;
        }

        // The analyser rejects undefined names, so this should not happen.
        return Value.FromNumber(0.0);
    }

    private void WriteName(string name, Value value, RuntimeScope scope, Fiber fiber)
    {
        if (fiber.Self != null && BulletRuntime.GetProperty(fiber.Self, name).HasValue)
        {
            BulletRuntime.SetProperty(fiber.Self, name, value);
            fiber.Self.RecordCourse(_world.Time);
            return;
        }

        if (!scope.TryAssign(name, value))
        {
            scope.Declare(name, value);
        }
    }

    // --- expressions ---

    private Value Evaluate(Expr expression, RuntimeScope scope, Fiber fiber)
    {
        if (expression is NumberLiteral)
        {
            NumberLiteral number = (NumberLiteral)expression;

            return Value.FromNumber(number.Value);
        }

        if (expression is AngleLiteral)
        {
            AngleLiteral angle = (AngleLiteral)expression;

            return Value.FromAngle(angle.Degrees);
        }

        if (expression is DurationLiteral)
        {
            DurationLiteral duration = (DurationLiteral)expression;

            return Value.FromDuration(duration.Seconds);
        }

        if (expression is ColorLiteral)
        {
            ColorLiteral color = (ColorLiteral)expression;

            return Value.FromColor(color.Value);
        }

        if (expression is StringLiteral)
        {
            StringLiteral text = (StringLiteral)expression;

            return Value.FromString(text.Value);
        }

        if (expression is BoolLiteral)
        {
            BoolLiteral boolean = (BoolLiteral)expression;

            return Value.FromBool(boolean.Value);
        }

        // `it` is an ordinary variable; `spread` declares it before the body.
        if (expression is ItExpr) return ReadName("it", scope, fiber);

        if (expression is IdentifierExpr)
        {
            IdentifierExpr identifier = (IdentifierExpr)expression;

            return ReadName(identifier.Name, scope, fiber);
        }

        if (expression is PlayerExpr) return Value.Nothing();

        if (expression is UnaryExpr)
        {
            UnaryExpr unary = (UnaryExpr)expression;

            return EvaluateUnary(unary, scope, fiber);
        }

        if (expression is BinaryExpr)
        {
            BinaryExpr binary = (BinaryExpr)expression;

            return EvaluateBinary(binary, scope, fiber);
        }

        if (expression is CallExpr)
        {
            CallExpr call = (CallExpr)expression;

            return EvaluateCall(call, scope, fiber);
        }

        return Value.FromNumber(0.0);
    }

    private Value EvaluateUnary(UnaryExpr unary, RuntimeScope scope, Fiber fiber)
    {
        Value operand = Evaluate(unary.Operand, scope, fiber);

        if (unary.Op == UnaryOp.Not)
        {
            return Value.FromBool(!operand.Bool);
        }

        return Value.SameKindAs(operand, -operand.Number);
    }

    private Value EvaluateBinary(BinaryExpr binary, RuntimeScope scope, Fiber fiber)
    {
        BinaryOp op = binary.Op;

        // && and || stop early, so the right side may not be evaluated.
        if (op == BinaryOp.And)
        {
            Value left = Evaluate(binary.Left, scope, fiber);
            if (!left.Bool) return Value.FromBool(false);

            return Value.FromBool(Evaluate(binary.Right, scope, fiber).Bool);
        }

        if (op == BinaryOp.Or)
        {
            Value left = Evaluate(binary.Left, scope, fiber);
            if (left.Bool) return Value.FromBool(true);

            return Value.FromBool(Evaluate(binary.Right, scope, fiber).Bool);
        }

        Value a = Evaluate(binary.Left, scope, fiber);
        Value b = Evaluate(binary.Right, scope, fiber);

        switch (op)
        {
            case BinaryOp.Equal: return Value.FromBool(BulletRuntime.AreEqual(a, b));
            case BinaryOp.NotEqual: return Value.FromBool(!BulletRuntime.AreEqual(a, b));
            case BinaryOp.Less: return Value.FromBool(a.Number < b.Number);
            case BinaryOp.LessEqual: return Value.FromBool(a.Number <= b.Number);
            case BinaryOp.Greater: return Value.FromBool(a.Number > b.Number);
            case BinaryOp.GreaterEqual: return Value.FromBool(a.Number >= b.Number);
        }

        return Arithmetic(a, op, b);
    }

    private static Value Arithmetic(Value a, BinaryOp op, Value b)
    {
        BinaryKind kind;

        switch (op)
        {
            case BinaryOp.Add: kind = BinaryKind.Add; break;
            case BinaryOp.Subtract: kind = BinaryKind.Subtract; break;
            case BinaryOp.Multiply: kind = BinaryKind.Multiply; break;
            case BinaryOp.Divide: kind = BinaryKind.Divide; break;
            default: kind = BinaryKind.Modulo; break;
        }

        return BulletRuntime.Arithmetic(a, kind, b);
    }

    private Value EvaluateCall(CallExpr call, RuntimeScope scope, Fiber fiber)
    {
        IdentifierExpr? callee = call.Callee as IdentifierExpr;

        if (callee == null)
        {
            return Value.FromNumber(0.0);
        }

        // Where the question is asked from: the bullet running this script, or
        // the boss if a pattern is asking.
        double fromX = fiber.Self != null ? fiber.Self.X : _world.SourceX;
        double fromY = fiber.Self != null ? fiber.Self.Y : _world.SourceY;

        switch (callee.Name)
        {
            case "angle_to":
                return Value.FromAngle(_world.AngleToPlayer(fromX, fromY));

            case "distance_to":
                return Value.FromNumber(_world.DistanceToPlayer(fromX, fromY));

            case "random":
            {
                double low = Evaluate(call.Arguments[0], scope, fiber).Number;
                double high = Evaluate(call.Arguments[1], scope, fiber).Number;

                return Value.FromNumber(low + _random.NextDouble() * (high - low));
            }

            case "sin":
            {
                double degrees = Evaluate(call.Arguments[0], scope, fiber).Number;
                return Value.FromNumber(Math.Sin(degrees * Math.PI / 180.0));
            }

            case "cos":
            {
                double degrees = Evaluate(call.Arguments[0], scope, fiber).Number;
                return Value.FromNumber(Math.Cos(degrees * Math.PI / 180.0));
            }
        }

        return Value.FromNumber(0.0);
    }
}
