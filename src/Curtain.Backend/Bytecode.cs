namespace Curtain.Backend;

// One instruction: an opcode and a single integer argument.
public class Instr
{
    public OpCode Op;
    public int A;

    public Instr(OpCode op, int a = 0)
    {
        Op = op;
        A = a;
    }
}

// A compiled body: one pattern, one `on spawn` block, or one branch of a
// `parallel`. This is the unit the VM executes.
public class Chunk
{
    public string Name;

    public List<Instr> Code = new List<Instr>();

    // Literals the code refers to by index, rather than inline.
    public List<Value> Constants = new List<Value>();

    // Property and function names, also by index.
    public List<string> Names = new List<string>();

    // How many local variable slots a frame running this chunk needs.
    public int LocalCount;

    // True for `parallel` branches. They run on their own fiber but share the
    // locals of the frame that spawned them.
    public bool SharesCallerLocals;

    public Chunk(string name)
    {
        Name = name;
    }

    public int AddConstant(Value value)
    {
        Constants.Add(value);
        return Constants.Count - 1;
    }

    // Names repeat a lot, so reuse an existing entry instead of duplicating.
    public int AddName(string name)
    {
        for (int i = 0; i < Names.Count; i++)
        {
            if (Names[i] == name)
            {
                return i;
            }
        }

        Names.Add(name);
        return Names.Count - 1;
    }
}

// Everything a `fire` instruction needs, worked out at compile time.
public class FireSpec
{
    // Null for the anonymous `fire bullet { ... }` form.
    public string? BulletTypeName;

    // The properties whose values are on the stack, in push order. A named
    // type's own properties come first so the ones on the `fire` overwrite them.
    public List<string> PropertyNames = new List<string>();

    // The chunk for the bullet type's `on spawn` block, or -1 if it has none.
    public int OnSpawnChunk = -1;
}

// A whole compiled file.
public class BytecodeProgram
{
    public List<Chunk> Chunks = new List<Chunk>();
    public List<FireSpec> Fires = new List<FireSpec>();

    // Pattern name -> chunk index.
    public Dictionary<string, int> PatternChunks = new Dictionary<string, int>();

    public int AddChunk(Chunk chunk)
    {
        Chunks.Add(chunk);
        return Chunks.Count - 1;
    }

    public int AddFire(FireSpec spec)
    {
        Fires.Add(spec);
        return Fires.Count - 1;
    }

    // Total instructions across every chunk.
    public int InstructionCount()
    {
        int total = 0;

        foreach (Chunk chunk in Chunks)
        {
            total = total + chunk.Code.Count;
        }

        return total;
    }
}
