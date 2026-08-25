namespace Curtain.Backend;

// Curtain's instruction set. It is a stack machine: operands are pushed, an
// instruction pops what it needs and pushes the result. The argument is an
// index into the constant pool, a local slot number, or a jump target.
public enum OpCode
{
    // values
    PushConst,        // A = index into the chunk's constants
    Pop,

    // variables
    LoadLocal,        // A = slot in the frame
    StoreLocal,       // A = slot in the frame

    // Inside `on spawn`, a bare `speed` means the bullet's own speed.
    LoadProp,         // A = index into the chunk's names
    StoreProp,        // A = index into the chunk's names

    // arithmetic and comparison
    Add, Subtract, Multiply, Divide, Modulo, Negate, Not,
    Equal, NotEqual, Less, LessEqual, Greater, GreaterEqual,

    // Rounds a value to a whole number, for `repeat` and `spread` counts.
    ToCount,

    // control flow
    Jump,             // A = instruction index to jump to
    JumpIfFalse,      // pops the test
    JumpIfFalseKeep,  // leaves the test on the stack — for &&
    JumpIfTrueKeep,   // leaves the test on the stack — for ||

    CallPattern,      // A = chunk index; pushes a frame on this same fiber
    Return,

    CallBuiltin,      // A = index into names; arity comes from the builtin table

    // the bullet-pattern instructions

    // Pops a duration and suspends the fiber for that long.
    Wait,

    // A = index into the program's fire table, which names the bullet type and
    // lists the properties whose values are sitting on the stack.
    Fire,

    // Pops count, arc, from, index; pushes the angle for that bullet.
    SpreadAngle,

    // A = 1 if a duration is on the stack, 0 for an instant turn. Re-executes
    // itself each frame until the turn is finished.
    Turn,

    Despawn,

    // A = chunk index. Starts it as a separate fiber running alongside.
    SpawnFiber,
    // Suspends until every fiber this frame spawned has finished.
    AwaitFibers
}
