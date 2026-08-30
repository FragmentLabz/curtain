using Curtain.Analysis;
using Curtain.Core.Syntax;

namespace Curtain.Backend;

// The bytecode compiler. Walks the same AST as the tree-walker, but writes
// instructions instead of running them.
//
// Pass 1 gives every pattern and `on spawn` block a chunk index so a pattern
// can call one that is not compiled yet; pass 2 fills the chunks in. The
// analyser has already run, so there is no error handling here.
public class Compiler
{
    private readonly AnalysisResult _analysis;
    private readonly BytecodeProgram _program = new BytecodeProgram();

    // Which chunk holds each bullet type's `on spawn` block.
    private readonly Dictionary<string, int> _onSpawnChunks = new Dictionary<string, int>();

    // The chunk currently being written into.
    private Chunk _chunk = new Chunk("<none>");

    // Slots belong to a frame, not a chunk. A `parallel` branch gets its own
    // chunk but keeps the enclosing frame's slots, so it can still see
    // variables declared before it.
    private SlotAllocator _slots = new SlotAllocator();

    private CompilerScope _scope = new CompilerScope(null);

    public Compiler(AnalysisResult analysis)
    {
        _analysis = analysis;
    }

    public BytecodeProgram Compile(CompilationUnit unit)
    {
        ReserveChunks(unit);

        foreach (Decl declaration in unit.Declarations)
        {
            if (declaration is PatternDecl)
            {
                PatternDecl pattern = (PatternDecl)declaration;

                int index = _program.PatternChunks[pattern.Name];
                CompileBody(_program.Chunks[index], pattern.Body);
            }
            else if (declaration is BulletDecl)
            {
                BulletDecl bullet = (BulletDecl)declaration;

                if (bullet.OnSpawn != null)
                {
                    int index = _onSpawnChunks[bullet.Name];
                    CompileBody(_program.Chunks[index], bullet.OnSpawn);
                }
            }
        }

        return _program;
    }

    // Pass 1: every pattern and on-spawn block gets an empty chunk and index.
    private void ReserveChunks(CompilationUnit unit)
    {
        foreach (Decl declaration in unit.Declarations)
        {
            if (declaration is PatternDecl)
            {
                PatternDecl pattern = (PatternDecl)declaration;

                if (!_program.PatternChunks.ContainsKey(pattern.Name))
                {
                    int index = _program.AddChunk(new Chunk("pattern " + pattern.Name));
                    _program.PatternChunks.Add(pattern.Name, index);
                }
            }
            else if (declaration is BulletDecl)
            {
                BulletDecl bullet = (BulletDecl)declaration;

                if (bullet.OnSpawn != null && !_onSpawnChunks.ContainsKey(bullet.Name))
                {
                    int index = _program.AddChunk(new Chunk(bullet.Name + " on spawn"));
                    _onSpawnChunks.Add(bullet.Name, index);
                }
            }
        }
    }

    // Starts a new frame: fresh chunk, slots and scope.
    private void CompileBody(Chunk chunk, Block body)
    {
        Chunk previousChunk = _chunk;
        SlotAllocator previousSlots = _slots;
        CompilerScope previousScope = _scope;

        _chunk = chunk;
        _slots = new SlotAllocator();
        _scope = new CompilerScope(null);

        CompileBlock(body);

        Emit(OpCode.Return);
        chunk.LocalCount = _slots.Count;

        _chunk = previousChunk;
        _slots = previousSlots;
        _scope = previousScope;
    }

    // --- statements ---

    private void CompileBlock(Block block)
    {
        CompilerScope outer = _scope;
        _scope = new CompilerScope(outer);

        foreach (Stmt statement in block.Statements)
        {
            CompileStatement(statement);
        }

        _scope = outer;
    }

    private void CompileStatement(Stmt statement)
    {
        if (statement is VarDecl)
        {
            VarDecl variable = (VarDecl)statement;

            CompileExpr(variable.Initialiser);

            int slot = _slots.Next();
            _scope.Declare(variable.Name, slot);

            Emit(OpCode.StoreLocal, slot);
        }
        else if (statement is AssignStmt)
        {
            AssignStmt assign = (AssignStmt)statement;

            CompileAssign(assign);
        }
        else if (statement is WaitStmt)
        {
            WaitStmt wait = (WaitStmt)statement;

            CompileExpr(wait.Duration);
            Emit(OpCode.Wait);
        }
        else if (statement is FireStmt)
        {
            FireStmt fire = (FireStmt)statement;

            CompileFire(fire);
        }
        else if (statement is RepeatStmt)
        {
            RepeatStmt repeat = (RepeatStmt)statement;

            CompileRepeat(repeat);
        }
        else if (statement is SpreadStmt)
        {
            SpreadStmt spread = (SpreadStmt)statement;

            CompileSpread(spread);
        }
        else if (statement is IfStmt)
        {
            IfStmt conditional = (IfStmt)statement;

            CompileIf(conditional);
        }
        else if (statement is ParallelStmt)
        {
            ParallelStmt parallel = (ParallelStmt)statement;

            CompileParallel(parallel);
        }
        else if (statement is TurnStmt)
        {
            TurnStmt turn = (TurnStmt)statement;

            CompileTurn(turn);
        }
        else if (statement is DespawnStmt)
        {
            Emit(OpCode.Despawn);
        }
        else if (statement is CallStmt)
        {
            CallStmt call = (CallStmt)statement;

            CompilePatternCall(call);
        }
    }

    private void CompileAssign(AssignStmt assign)
    {
        IdentifierExpr? target = assign.Target as IdentifierExpr;

        if (target == null)
        {
            return;
        }

        int slot = _scope.Resolve(target.Name);

        // Not a local, so it can only be a bullet property inside `on spawn`.
        bool isProperty = slot < 0;
        int nameIndex = isProperty ? _chunk.AddName(target.Name) : 0;

        if (assign.Op != AssignOp.Assign)
        {
            // `a += 13deg` is "load a, push 13deg, add, store a".
            if (isProperty) Emit(OpCode.LoadProp, nameIndex);
            else Emit(OpCode.LoadLocal, slot);
        }

        CompileExpr(assign.Value);

        switch (assign.Op)
        {
            case AssignOp.Add: Emit(OpCode.Add); break;
            case AssignOp.Subtract: Emit(OpCode.Subtract); break;
            case AssignOp.Multiply: Emit(OpCode.Multiply); break;
            case AssignOp.Divide: Emit(OpCode.Divide); break;
        }

        if (isProperty) Emit(OpCode.StoreProp, nameIndex);
        else Emit(OpCode.StoreLocal, slot);
    }

    // repeat N { body } becomes a counted loop over two hidden slots: a limit
    // and a counter, with the body between a test at the top and a jump back.
    private void CompileRepeat(RepeatStmt repeat)
    {
        int limit = _slots.Next();
        int counter = _slots.Next();

        CompileExpr(repeat.Count);
        Emit(OpCode.ToCount);
        Emit(OpCode.StoreLocal, limit);

        EmitConst(Value.FromNumber(0.0));
        Emit(OpCode.StoreLocal, counter);

        int top = Here();

        Emit(OpCode.LoadLocal, counter);
        Emit(OpCode.LoadLocal, limit);
        Emit(OpCode.Less);

        int exit = EmitJump(OpCode.JumpIfFalse);

        CompileBlock(repeat.Body);

        Emit(OpCode.LoadLocal, counter);
        EmitConst(Value.FromNumber(1.0));
        Emit(OpCode.Add);
        Emit(OpCode.StoreLocal, counter);

        EmitJumpTo(OpCode.Jump, top);
        PatchJump(exit);
    }

    // Same shape as repeat, but each turn of the loop works out `it` first.
    private void CompileSpread(SpreadStmt spread)
    {
        int count = _slots.Next();
        int arc = _slots.Next();
        int from = _slots.Next();
        int counter = _slots.Next();

        CompileExpr(spread.Count);
        Emit(OpCode.ToCount);
        Emit(OpCode.StoreLocal, count);

        CompileExpr(spread.Arc);
        Emit(OpCode.StoreLocal, arc);

        CompileExpr(spread.From);
        Emit(OpCode.StoreLocal, from);

        EmitConst(Value.FromNumber(0.0));
        Emit(OpCode.StoreLocal, counter);

        int top = Here();

        Emit(OpCode.LoadLocal, counter);
        Emit(OpCode.LoadLocal, count);
        Emit(OpCode.Less);

        int exit = EmitJump(OpCode.JumpIfFalse);

        // `it` is an ordinary local in a scope of its own, so a nested spread
        // shadows the outer one instead of overwriting it.
        CompilerScope outer = _scope;
        _scope = new CompilerScope(outer);

        int itSlot = _slots.Next();
        _scope.Declare("it", itSlot);

        Emit(OpCode.LoadLocal, count);
        Emit(OpCode.LoadLocal, arc);
        Emit(OpCode.LoadLocal, from);
        Emit(OpCode.LoadLocal, counter);
        Emit(OpCode.SpreadAngle);
        Emit(OpCode.StoreLocal, itSlot);

        CompileBlock(spread.Body);

        _scope = outer;

        Emit(OpCode.LoadLocal, counter);
        EmitConst(Value.FromNumber(1.0));
        Emit(OpCode.Add);
        Emit(OpCode.StoreLocal, counter);

        EmitJumpTo(OpCode.Jump, top);
        PatchJump(exit);
    }

    private void CompileIf(IfStmt conditional)
    {
        CompileExpr(conditional.Condition);

        int toElse = EmitJump(OpCode.JumpIfFalse);

        CompileBlock(conditional.Then);

        if (conditional.Else == null)
        {
            PatchJump(toElse);
            return;
        }

        int toEnd = EmitJump(OpCode.Jump);
        PatchJump(toElse);

        CompileBlock(conditional.Else);
        PatchJump(toEnd);
    }

    // Each branch becomes its own chunk, run as its own fiber. Branch chunks
    // share this frame's slots, so a variable declared before the `parallel`
    // is still readable inside it.
    private void CompileParallel(ParallelStmt parallel)
    {
        foreach (Stmt statement in parallel.Body.Statements)
        {
            Chunk branch = new Chunk(_chunk.Name + " (parallel branch)");
            branch.SharesCallerLocals = true;

            int index = _program.AddChunk(branch);

            Chunk previousChunk = _chunk;
            CompilerScope previousScope = _scope;

            _chunk = branch;
            _scope = new CompilerScope(previousScope);

            CompileStatement(statement);
            Emit(OpCode.Return);

            _chunk = previousChunk;
            _scope = previousScope;

            // The branch used this frame's slots, so the frame must fit them.
            branch.LocalCount = _slots.Count;

            Emit(OpCode.SpawnFiber, index);
        }

        Emit(OpCode.AwaitFibers);
    }

    private void CompileTurn(TurnStmt turn)
    {
        // The target is always the player for now, so nothing is pushed.
        if (turn.Duration != null)
        {
            CompileExpr(turn.Duration);
            Emit(OpCode.Turn, 1);
        }
        else
        {
            Emit(OpCode.Turn, 0);
        }
    }

    private void CompilePatternCall(CallStmt call)
    {
        IdentifierExpr? callee = call.Call.Callee as IdentifierExpr;

        if (callee == null)
        {
            return;
        }

        int index;
        if (_program.PatternChunks.TryGetValue(callee.Name, out index))
        {
            Emit(OpCode.CallPattern, index);
        }
    }

    private void CompileFire(FireStmt fire)
    {
        FireSpec spec = new FireSpec();
        spec.BulletTypeName = fire.BulletType;

        // A named type's properties go first so the ones on the `fire` win.
        if (fire.BulletType != null)
        {
            BulletSymbol? symbol;
            if (_analysis.Bullets.TryGetValue(fire.BulletType, out symbol))
            {
                foreach (PropertyInit property in symbol.Declaration.Properties)
                {
                    CompileExpr(property.Value);
                    spec.PropertyNames.Add(property.Name);
                }

                int onSpawn;
                if (_onSpawnChunks.TryGetValue(fire.BulletType, out onSpawn))
                {
                    spec.OnSpawnChunk = onSpawn;
                }
            }
        }

        foreach (PropertyInit property in fire.Properties)
        {
            CompileExpr(property.Value);
            spec.PropertyNames.Add(property.Name);
        }

        Emit(OpCode.Fire, _program.AddFire(spec));
    }

    // --- expressions ---

    private void CompileExpr(Expr expression)
    {
        if (expression is NumberLiteral)
        {
            NumberLiteral number = (NumberLiteral)expression;

            EmitConst(Value.FromNumber(number.Value));
            return;
        }

        if (expression is AngleLiteral)
        {
            AngleLiteral angle = (AngleLiteral)expression;

            EmitConst(Value.FromAngle(angle.Degrees));
            return;
        }

        if (expression is DurationLiteral)
        {
            DurationLiteral duration = (DurationLiteral)expression;

            EmitConst(Value.FromDuration(duration.Seconds));
            return;
        }

        if (expression is ColorLiteral)
        {
            ColorLiteral color = (ColorLiteral)expression;

            EmitConst(Value.FromColor(color.Value));
            return;
        }

        if (expression is StringLiteral)
        {
            StringLiteral text = (StringLiteral)expression;

            EmitConst(Value.FromString(text.Value));
            return;
        }

        if (expression is BoolLiteral)
        {
            BoolLiteral boolean = (BoolLiteral)expression;

            EmitConst(Value.FromBool(boolean.Value));
            return;
        }

        // `player` has no value of its own, but is still pushed so
        // `angle_to(player)` has the argument count the builtin expects.
        if (expression is PlayerExpr) { EmitConst(Value.Nothing()); return; }

        if (expression is ItExpr) { CompileLoad("it"); return; }
        if (expression is IdentifierExpr)
        {
            IdentifierExpr identifier = (IdentifierExpr)expression;

            CompileLoad(identifier.Name);
            return;
        }

        if (expression is UnaryExpr)
        {
            UnaryExpr unary = (UnaryExpr)expression;

            CompileUnary(unary);
            return;
        }

        if (expression is BinaryExpr)
        {
            BinaryExpr binary = (BinaryExpr)expression;

            CompileBinary(binary);
            return;
        }

        if (expression is CallExpr)
        {
            CallExpr call = (CallExpr)expression;

            CompileBuiltinCall(call);
            return;
        }

        // Nothing else can reach here after a clean analysis.
        EmitConst(Value.FromNumber(0.0));
    }

    private void CompileLoad(string name)
    {
        int slot = _scope.Resolve(name);

        if (slot >= 0)
        {
            Emit(OpCode.LoadLocal, slot);
        }
        else
        {
            Emit(OpCode.LoadProp, _chunk.AddName(name));
        }
    }

    private void CompileUnary(UnaryExpr unary)
    {
        CompileExpr(unary.Operand);

        if (unary.Op == UnaryOp.Not) Emit(OpCode.Not);
        else Emit(OpCode.Negate);
    }

    private void CompileBinary(BinaryExpr binary)
    {
        // && and || stop early, so they compile to jumps: evaluate the left
        // and only touch the right if the answer is still in doubt.
        if (binary.Op == BinaryOp.And)
        {
            CompileExpr(binary.Left);

            int skip = EmitJump(OpCode.JumpIfFalseKeep);
            Emit(OpCode.Pop);
            CompileExpr(binary.Right);
            PatchJump(skip);
            return;
        }

        if (binary.Op == BinaryOp.Or)
        {
            CompileExpr(binary.Left);

            int skip = EmitJump(OpCode.JumpIfTrueKeep);
            Emit(OpCode.Pop);
            CompileExpr(binary.Right);
            PatchJump(skip);
            return;
        }

        CompileExpr(binary.Left);
        CompileExpr(binary.Right);

        switch (binary.Op)
        {
            case BinaryOp.Add: Emit(OpCode.Add); break;
            case BinaryOp.Subtract: Emit(OpCode.Subtract); break;
            case BinaryOp.Multiply: Emit(OpCode.Multiply); break;
            case BinaryOp.Divide: Emit(OpCode.Divide); break;
            case BinaryOp.Modulo: Emit(OpCode.Modulo); break;
            case BinaryOp.Equal: Emit(OpCode.Equal); break;
            case BinaryOp.NotEqual: Emit(OpCode.NotEqual); break;
            case BinaryOp.Less: Emit(OpCode.Less); break;
            case BinaryOp.LessEqual: Emit(OpCode.LessEqual); break;
            case BinaryOp.Greater: Emit(OpCode.Greater); break;
            case BinaryOp.GreaterEqual: Emit(OpCode.GreaterEqual); break;
        }
    }

    private void CompileBuiltinCall(CallExpr call)
    {
        IdentifierExpr? callee = call.Callee as IdentifierExpr;

        if (callee == null)
        {
            EmitConst(Value.FromNumber(0.0));
            return;
        }

        foreach (Expr argument in call.Arguments)
        {
            CompileExpr(argument);
        }

        Emit(OpCode.CallBuiltin, _chunk.AddName(callee.Name));
    }

    // --- emitting ---

    private void Emit(OpCode op, int a = 0)
    {
        _chunk.Code.Add(new Instr(op, a));
    }

    private void EmitConst(Value value)
    {
        Emit(OpCode.PushConst, _chunk.AddConstant(value));
    }

    private int Here()
    {
        return _chunk.Code.Count;
    }

    // A forward jump does not know its target yet, so it goes out with a
    // placeholder that PatchJump fills in later.
    private int EmitJump(OpCode op)
    {
        Emit(op, -1);
        return _chunk.Code.Count - 1;
    }

    private void EmitJumpTo(OpCode op, int target)
    {
        Emit(op, target);
    }

    private void PatchJump(int jumpIndex)
    {
        _chunk.Code[jumpIndex].A = _chunk.Code.Count;
    }
}
