namespace Curtain.Backend;

// The runtime twin of Curtain.Analysis.Scope: same shape, but it holds values
// instead of types.
public class RuntimeScope
{
    private readonly Dictionary<string, Value> _values = new Dictionary<string, Value>();

    public RuntimeScope? Parent { get; }

    public RuntimeScope(RuntimeScope? parent)
    {
        Parent = parent;
    }

    public void Declare(string name, Value value)
    {
        _values[name] = value;
    }

    public Value? Lookup(string name)
    {
        RuntimeScope? scope = this;

        while (scope != null)
        {
            Value found;
            if (scope._values.TryGetValue(name, out found))
            {
                return found;
            }

            scope = scope.Parent;
        }

        return null;
    }

    // Writes to the scope the variable was declared in, not this one. Without
    // the walk, `a += 13deg` inside a `repeat` would make a fresh `a` each time.
    public bool TryAssign(string name, Value value)
    {
        RuntimeScope? scope = this;

        while (scope != null)
        {
            if (scope._values.ContainsKey(name))
            {
                scope._values[name] = value;
                return true;
            }

            scope = scope.Parent;
        }

        return false;
    }
}
