namespace Curtain.Backend;

// Tracks which variable lives in which slot, so the VM can use an array index
// instead of a name lookup.
public class CompilerScope
{
    private readonly Dictionary<string, int> _slots = new Dictionary<string, int>();

    public CompilerScope? Parent { get; }

    public CompilerScope(CompilerScope? parent)
    {
        Parent = parent;
    }

    public void Declare(string name, int slot)
    {
        _slots[name] = slot;
    }

    // Walks outwards until it finds the name. Returns -1 when there is none,
    // which after a clean analysis can only mean a bullet property.
    public int Resolve(string name)
    {
        CompilerScope? scope = this;

        while (scope != null)
        {
            int slot;
            if (scope._slots.TryGetValue(name, out slot))
            {
                return slot;
            }

            scope = scope.Parent;
        }

        return -1;
    }
}

// Hands out slot numbers for one frame's locals. Slots are never reused, even
// after a block ends.
public class SlotAllocator
{
    public int Count;

    public int Next()
    {
        int slot = Count;
        Count = Count + 1;
        return slot;
    }
}
