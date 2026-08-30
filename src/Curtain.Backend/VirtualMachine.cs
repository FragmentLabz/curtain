using Curtain.Analysis;

namespace Curtain.Backend;

// The bytecode virtual machine. Same scheduler shape as the tree-walker, but a
// fiber here is a stack of frames and running one is a loop over instructions
// instead of a walk of the syntax tree.
public class VirtualMachine : IBackend
{
    public const double FrameSeconds = Interpreter.FrameSeconds;

    private const int MaxBullets = 100000;
    private const int MaxCallDepth = 64;

    // Instructions one fiber may run in a single resume before we call it
    // stuck. Set high, since a spread of 500 inside a repeat of 100 is fine.
    private const int MaxStepsPerResume = 2000000;

    private const int MaxResumesPerFrame = 100000;

    // Adding 1/60 sixty times does not give exactly 1, so a wake-up time needs
    // a microsecond of slack. Same note as Interpreter.cs.
    private const double TimeSlack = 0.000001;

    private readonly BytecodeProgram _program;
    private readonly World _world;
    private readonly Random _random;

    private readonly List<VmFiber> _fibers = new List<VmFiber>();
    private readonly List<VmFiber> _newFibers = new List<VmFiber>();

    private RunResult _result = new RunResult();
    private bool _recordTracks;

    public string Name
    {
        get { return "bytecode VM"; }
    }

    public World World
    {
        get { return _world; }
    }

    public BytecodeProgram Program
    {
        get { return _program; }
    }

    public VirtualMachine(BytecodeProgram program, World world, int randomSeed = 20260817)
    {
        _program = program;
        _world = world;
        _random = new Random(randomSeed);
    }

    // --- the scheduler ---

    public RunResult Run(string patternName, double seconds)
    {
        return Run(patternName, seconds, false);
    }

    public RunResult Run(string patternName, double seconds, bool recordTracks)
    {
        RunResult result = Begin(patternName, recordTracks);

        if (result.Errors.Count > 0)
        {
            return result;
        }

        while (_world.Time < seconds)
        {
            if (!StepFrame())
            {
                break;
            }
        }

        Finish();

        return result;
    }

    // Starts a pattern without running it. A game loop calls this once and
    // then drives StepFrame itself, a frame per Update.
    public RunResult Begin(string patternName, bool recordTracks)
    {
        _recordTracks = recordTracks;
        _result = new RunResult();
        _fibers.Clear();
        _newFibers.Clear();

        int chunkIndex;
        if (!_program.PatternChunks.TryGetValue(patternName, out chunkIndex))
        {
            _result.Errors.Add($"no pattern named '{patternName}'");
            return _result;
        }

        StartFiber(chunkIndex, null, null);
        FoldInNewFibers();

        return _result;
    }

    // Runs a single frame. False means the pattern is over, either because it
    // ran out or because something went wrong.
    public bool StepFrame()
    {
        ResumeDueFibers();

        _world.Advance(FrameSeconds);
        _result.FramesRun = _result.FramesRun + 1;

        int alive = _world.CountAlive();
        if (alive > _result.PeakBullets)
        {
            _result.PeakBullets = alive;
        }

        if (AllFibersFinished() && alive == 0)
        {
            _result.FinishedNaturally = true;
            return false;
        }

        if (_result.Errors.Count > 0)
        {
            return false;
        }

        return true;
    }

    // Totals that only make sense once the run has stopped.
    public void Finish()
    {
        _result.ElapsedSeconds = _world.Time;
        _result.BulletsAliveAtEnd = _world.CountAlive();
    }

    private void ResumeDueFibers()
    {
        int resumes = 0;
        bool didSomething = true;

        while (didSomething)
        {
            didSomething = false;

            for (int i = 0; i < _fibers.Count; i++)
            {
                VmFiber fiber = _fibers[i];

                if (fiber.Finished)
                {
                    continue;
                }

                if (!fiber.Running || (fiber.Self != null && !fiber.Self.IsAlive))
                {
                    fiber.Finished = true;
                    continue;
                }

                if (fiber.WakeAt > _world.Time + TimeSlack)
                {
                    continue;
                }

                Step(fiber);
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
        foreach (VmFiber fiber in _newFibers)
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
        foreach (VmFiber fiber in _fibers)
        {
            if (!fiber.Finished)
            {
                return false;
            }
        }

        return true;
    }

    // Starts a chunk as a new fiber. `sharedLocals` is passed for `parallel`
    // branches, which keep the locals of the frame that spawned them.
    private VmFiber StartFiber(int chunkIndex, Bullet? self, Value[]? sharedLocals)
    {
        Chunk chunk = _program.Chunks[chunkIndex];

        Value[] locals = sharedLocals ?? NewLocals(chunk);

        VmFiber fiber = new VmFiber(_world.Time, self);
        fiber.Frames.Add(new Frame(chunk, locals));

        _newFibers.Add(fiber);
        return fiber;
    }

    private static Value[] NewLocals(Chunk chunk)
    {
        Value[] locals = new Value[chunk.LocalCount];

        for (int i = 0; i < locals.Length; i++)
        {
            locals[i] = Value.FromNumber(0.0);
        }

        return locals;
    }

    // --- the interpreter loop ---

    // Runs one fiber until it suspends or finishes.
    private void Step(VmFiber fiber)
    {
        int steps = 0;

        while (true)
        {
            steps = steps + 1;
            if (steps > MaxStepsPerResume)
            {
                _result.Errors.Add("a script ran far too long without pausing — stopping");
                fiber.Running = false;
                fiber.Finished = true;
                return;
            }

            if (fiber.Frames.Count == 0)
            {
                fiber.Finished = true;
                return;
            }

            Frame frame = fiber.Top();

            // Falling off the end of a chunk is the same as returning.
            if (frame.Ip >= frame.Chunk.Code.Count)
            {
                fiber.Frames.RemoveAt(fiber.Frames.Count - 1);
                continue;
            }

            Instr instruction = frame.Chunk.Code[frame.Ip];

            switch (instruction.Op)
            {
                case OpCode.PushConst:
                    frame.Push(frame.Chunk.Constants[instruction.A]);
                    frame.Ip++;
                    break;

                case OpCode.Pop:
                    frame.Pop();
                    frame.Ip++;
                    break;

                case OpCode.LoadLocal:
                    frame.Push(frame.Locals[instruction.A]);
                    frame.Ip++;
                    break;

                case OpCode.StoreLocal:
                    frame.Locals[instruction.A] = frame.Pop();
                    frame.Ip++;
                    break;

                case OpCode.LoadProp:
                {
                    string name = frame.Chunk.Names[instruction.A];
                    Value? property;

                    if (fiber.Self != null)
                    {
                        property = BulletRuntime.GetProperty(fiber.Self, name);
                    }
                    else
                    {
                        property = null;
                    }

                    frame.Push(property ?? Value.FromNumber(0.0));
                    frame.Ip++;
                    break;
                }

                case OpCode.StoreProp:
                {
                    string name = frame.Chunk.Names[instruction.A];
                    Value value = frame.Pop();

                    if (fiber.Self != null)
                    {
                        BulletRuntime.SetProperty(fiber.Self, name, value);
                        fiber.Self.RecordCourse(_world.Time);
                    }

                    frame.Ip++;
                    break;
                }

                case OpCode.Add: BinaryOp(frame, BinaryKind.Add); break;
                case OpCode.Subtract: BinaryOp(frame, BinaryKind.Subtract); break;
                case OpCode.Multiply: BinaryOp(frame, BinaryKind.Multiply); break;
                case OpCode.Divide: BinaryOp(frame, BinaryKind.Divide); break;
                case OpCode.Modulo: BinaryOp(frame, BinaryKind.Modulo); break;

                case OpCode.Negate:
                {
                    Value operand = frame.Pop();
                    frame.Push(Value.SameKindAs(operand, -operand.Number));
                    frame.Ip++;
                    break;
                }

                case OpCode.Not:
                    frame.Push(Value.FromBool(!frame.Pop().Bool));
                    frame.Ip++;
                    break;

                case OpCode.Equal: Compare(frame, OpCode.Equal); break;
                case OpCode.NotEqual: Compare(frame, OpCode.NotEqual); break;
                case OpCode.Less: Compare(frame, OpCode.Less); break;
                case OpCode.LessEqual: Compare(frame, OpCode.LessEqual); break;
                case OpCode.Greater: Compare(frame, OpCode.Greater); break;
                case OpCode.GreaterEqual: Compare(frame, OpCode.GreaterEqual); break;

                case OpCode.ToCount:
                {
                    Value count = frame.Pop();
                    frame.Push(Value.FromNumber(Math.Round(count.Number)));
                    frame.Ip++;
                    break;
                }

                case OpCode.Jump:
                    frame.Ip = instruction.A;
                    break;

                case OpCode.JumpIfFalse:
                {
                    Value test = frame.Pop();
                    frame.Ip = test.Bool ? frame.Ip + 1 : instruction.A;
                    break;
                }

                case OpCode.JumpIfFalseKeep:
                    frame.Ip = frame.Peek().Bool ? frame.Ip + 1 : instruction.A;
                    break;

                case OpCode.JumpIfTrueKeep:
                    frame.Ip = frame.Peek().Bool ? instruction.A : frame.Ip + 1;
                    break;

                case OpCode.CallPattern:
                {
                    frame.Ip++;

                    if (fiber.Frames.Count >= MaxCallDepth)
                    {
                        _result.Errors.Add(
                            $"pattern calls nested more than {MaxCallDepth} deep — is a pattern calling itself?");

                        fiber.Running = false;
                        fiber.Finished = true;
                        return;
                    }

                    Chunk target = _program.Chunks[instruction.A];
                    fiber.Frames.Add(new Frame(target, NewLocals(target)));
                    break;
                }

                case OpCode.Return:
                    fiber.Frames.RemoveAt(fiber.Frames.Count - 1);

                    if (fiber.Frames.Count == 0)
                    {
                        fiber.Finished = true;
                        return;
                    }
                    break;

                case OpCode.CallBuiltin:
                    CallBuiltin(fiber, frame, frame.Chunk.Names[instruction.A]);
                    frame.Ip++;
                    break;

                // the bullet-pattern instructions

                case OpCode.Wait:
                {
                    Value duration = frame.Pop();
                    frame.Ip++;

                    double seconds = duration.Number;
                    if (seconds < 0.0) seconds = 0.0;

                    fiber.WakeAt = _world.Time + seconds;
                    return;
                }

                case OpCode.Fire:
                    ExecuteFire(fiber, frame, _program.Fires[instruction.A]);
                    frame.Ip++;
                    break;

                case OpCode.SpreadAngle:
                {
                    // Pushed as count, arc, from, index, so they come off in
                    // the opposite order.
                    double index = frame.Pop().Number;
                    double from = frame.Pop().Number;
                    double arc = frame.Pop().Number;
                    double count = frame.Pop().Number;

                    frame.Push(Value.FromAngle(
                        BulletRuntime.SpreadAngle(count, arc, from, index)));

                    frame.Ip++;
                    break;
                }

                case OpCode.Turn:
                    if (ExecuteTurn(fiber, frame, instruction.A == 1))
                    {
                        // Still turning, so come back to this instruction next frame.
                        fiber.WakeAt = _world.Time + FrameSeconds;
                        return;
                    }
                    break;

                case OpCode.Despawn:
                    fiber.Running = false;

                    if (fiber.Self != null)
                    {
                        fiber.Self.IsAlive = false;
                    }

                    fiber.Finished = true;
                    return;

                case OpCode.SpawnFiber:
                {
                    Chunk branch = _program.Chunks[instruction.A];

                    // `parallel` branches share the locals of the frame that
                    // spawned them, so a variable declared before the
                    // `parallel` is still visible inside it.
                    Value[]? shared = branch.SharesCallerLocals ? frame.Locals : null;

                    VmFiber child = StartFiber(instruction.A, fiber.Self, shared);
                    frame.Spawned.Add(child);

                    frame.Ip++;
                    break;
                }

                case OpCode.AwaitFibers:
                    if (AnyStillRunning(frame.Spawned))
                    {
                        fiber.WakeAt = _world.Time + FrameSeconds;
                        return;
                    }

                    frame.Spawned.Clear();
                    frame.Ip++;
                    break;

                default:
                    frame.Ip++;
                    break;
            }
        }
    }

    private static bool AnyStillRunning(List<VmFiber> fibers)
    {
        foreach (VmFiber fiber in fibers)
        {
            if (!fiber.Finished)
            {
                return true;
            }
        }

        return false;
    }

    private static void BinaryOp(Frame frame, BinaryKind kind)
    {
        Value right = frame.Pop();
        Value left = frame.Pop();

        frame.Push(BulletRuntime.Arithmetic(left, kind, right));
        frame.Ip++;
    }

    private static void Compare(Frame frame, OpCode op)
    {
        Value right = frame.Pop();
        Value left = frame.Pop();

        bool answer;

        switch (op)
        {
            case OpCode.Equal: answer = BulletRuntime.AreEqual(left, right); break;
            case OpCode.NotEqual: answer = !BulletRuntime.AreEqual(left, right); break;
            case OpCode.Less: answer = left.Number < right.Number; break;
            case OpCode.LessEqual: answer = left.Number <= right.Number; break;
            case OpCode.Greater: answer = left.Number > right.Number; break;
            default: answer = left.Number >= right.Number; break;
        }

        frame.Push(Value.FromBool(answer));
        frame.Ip++;
    }

    private void CallBuiltin(VmFiber fiber, Frame frame, string name)
    {
        // Where the question is asked from: the bullet running this script, or
        // the boss if a pattern is asking.
        double fromX = fiber.Self != null ? fiber.Self.X : _world.SourceX;
        double fromY = fiber.Self != null ? fiber.Self.Y : _world.SourceY;

        BuiltinFunction? function = Builtins.Find(name);
        int arity = function != null ? function.Parameters.Count : 0;

        // Arguments come off the stack in reverse.
        Value[] arguments = new Value[arity];

        for (int i = arity - 1; i >= 0; i--)
        {
            arguments[i] = frame.Pop();
        }

        switch (name)
        {
            case "angle_to":
                frame.Push(Value.FromAngle(_world.AngleToPlayer(fromX, fromY)));
                break;

            case "distance_to":
                frame.Push(Value.FromNumber(_world.DistanceToPlayer(fromX, fromY)));
                break;

            case "random":
            {
                double low = arguments[0].Number;
                double high = arguments[1].Number;

                frame.Push(Value.FromNumber(low + _random.NextDouble() * (high - low)));
                break;
            }

            case "sin":
                frame.Push(Value.FromNumber(Math.Sin(arguments[0].Number * Math.PI / 180.0)));
                break;

            case "cos":
                frame.Push(Value.FromNumber(Math.Cos(arguments[0].Number * Math.PI / 180.0)));
                break;

            default:
                frame.Push(Value.FromNumber(0.0));
                break;
        }
    }

    private void ExecuteFire(VmFiber fiber, Frame frame, FireSpec spec)
    {
        int count = spec.PropertyNames.Count;

        // Pop first either way, so the stack stays balanced even if we bail
        // out at the bullet limit below.
        Value[] values = new Value[count];

        for (int i = count - 1; i >= 0; i--)
        {
            values[i] = frame.Pop();
        }

        if (_world.Bullets.Count >= MaxBullets)
        {
            if (_result.Errors.Count == 0)
            {
                _result.Errors.Add($"more than {MaxBullets} bullets alive at once — stopping");
            }

            return;
        }

        Bullet bullet = BulletRuntime.Spawn(_world, fiber.Self);
        bullet.TypeName = spec.BulletTypeName;

        for (int i = 0; i < count; i++)
        {
            BulletRuntime.SetProperty(bullet, spec.PropertyNames[i], values[i]);
        }

        _world.Bullets.Add(bullet);

        string typeName = bullet.TypeName ?? "bullet";
        _result.Spawns.Add(new SpawnEvent(_world.Time, typeName, bullet));

        if (_recordTracks)
        {
            bullet.Track = new BulletTrack(typeName, bullet.Color.ToString(), bullet.Radius);
            bullet.RecordCourse(_world.Time);

            _result.Tracks.Add(bullet.Track);
        }

        if (spec.OnSpawnChunk >= 0)
        {
            StartFiber(spec.OnSpawnChunk, bullet, null);
        }
    }

    // Returns true while the turn is still going, which tells Step to come
    // back to this same instruction next frame.
    private bool ExecuteTurn(VmFiber fiber, Frame frame, bool hasDuration)
    {
        Bullet? self = fiber.Self;

        if (fiber.Turn == null)
        {
            double duration = hasDuration ? frame.Pop().Number : 0.0;

            // `turn` outside a bullet has nothing to turn.
            if (self == null)
            {
                frame.Ip++;
                return false;
            }

            double target = _world.AngleToPlayer(self.X, self.Y);

            if (!hasDuration || duration <= 0.0)
            {
                self.Angle = target;
                self.RecordCourse(_world.Time);
                frame.Ip++;
                return false;
            }

            TurnState state = new TurnState();
            state.Start = self.Angle;
            state.Sweep = BulletRuntime.ShortestTurn(self.Angle, target);
            state.Duration = duration;
            state.Elapsed = 0.0;

            fiber.Turn = state;
            return true;
        }

        TurnState turn = fiber.Turn;
        turn.Elapsed = turn.Elapsed + FrameSeconds;

        double howFar = turn.Elapsed / turn.Duration;
        if (howFar > 1.0) howFar = 1.0;

        if (self != null)
        {
            self.Angle = World.Normalise(turn.Start + turn.Sweep * howFar);
            self.RecordCourse(_world.Time);
        }

        bool stillGoing = turn.Elapsed < turn.Duration
            && fiber.Running
            && self != null
            && self.IsAlive;

        if (stillGoing)
        {
            return true;
        }

        fiber.Turn = null;
        frame.Ip++;
        return false;
    }
}
