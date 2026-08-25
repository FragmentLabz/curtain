namespace Curtain.Backend;

// One call frame: which chunk is running, where in it we are, its locals and
// its working stack.
public class Frame
{
    public Chunk Chunk;
    public int Ip;
    public Value[] Locals;
    public List<Value> Stack = new List<Value>();

    // Fibers started by a `parallel` in this frame, which AwaitFibers waits on.
    public List<VmFiber> Spawned = new List<VmFiber>();

    public Frame(Chunk chunk, Value[] locals)
    {
        Chunk = chunk;
        Ip = 0;
        Locals = locals;
    }

    public void Push(Value value)
    {
        Stack.Add(value);
    }

    public Value Pop()
    {
        if (Stack.Count == 0)
        {
            // Cannot happen after a clean compile. Zero keeps the run going.
            return Value.FromNumber(0.0);
        }

        Value top = Stack[Stack.Count - 1];
        Stack.RemoveAt(Stack.Count - 1);
        return top;
    }

    public Value Peek()
    {
        if (Stack.Count == 0)
        {
            return Value.FromNumber(0.0);
        }

        return Stack[Stack.Count - 1];
    }
}

// A `turn toward player over 0.5s` in progress. The Turn instruction stays put
// until the turn is done, nudging the angle a little further each frame.
public class TurnState
{
    public double Start;
    public double Sweep;
    public double Duration;
    public double Elapsed;
}

// An independently running script: a stack of frames, plus when to wake it up.
public class VmFiber
{
    // The fiber is built empty and its first frame pushed in a moment later.
    public List<Frame> Frames = new List<Frame>();

    public double WakeAt;
    public bool Finished;
    public bool Running = true;

    // The bullet this fiber belongs to, for `on spawn` scripts.
    public Bullet? Self;

    public TurnState? Turn;

    public VmFiber(double wakeAt, Bullet? self)
    {
        WakeAt = wakeAt;
        Self = self;
    }

    public Frame Top()
    {
        return Frames[Frames.Count - 1];
    }
}
