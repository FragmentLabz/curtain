namespace Curtain.Analysis;

// A block of variables, with a link to the block around it.
// Looking a name up walks outwards until it finds it or runs out of parents.
public class Scope
{
    private Dictionary<string, VariableSymbol> _variables =
        new Dictionary<string, VariableSymbol>();

    // Null for the outermost scope, which is where the walk stops.
    private Scope? _parent;

    public Scope? Parent
    {
        get { return _parent; }
    }

    public Scope(Scope? parent)
    {
        _parent = parent;
    }

    // Adds a variable, returning false if this scope already has that name.
    // Only checks THIS scope, so shadowing an outer variable is allowed.
    public bool TryDeclare(VariableSymbol symbol)
    {
        if (_variables.ContainsKey(symbol.Name))
        {
            return false;
        }

        _variables.Add(symbol.Name, symbol);
        return true;
    }

    // Looks in this scope only.
    public VariableSymbol? LookupLocal(string name)
    {
        VariableSymbol? found;
        if (_variables.TryGetValue(name, out found))
        {
            return found;
        }

        return null;
    }

    // Looks in this scope, then the parent, then the parent's parent, and so on.
    public VariableSymbol? Lookup(string name)
    {
        Scope? scope = this;

        while (scope != null)
        {
            VariableSymbol? found = scope.LookupLocal(name);
            if (found != null)
            {
                return found;
            }

            scope = scope.Parent;
        }

        return null;
    }

    // Every name visible from here, for "did you mean...?" suggestions.
    public List<string> AllVisibleNames()
    {
        List<string> names = new List<string>();
        Scope? scope = this;

        while (scope != null)
        {
            foreach (string name in scope._variables.Keys)
            {
                if (!names.Contains(name))
                {
                    names.Add(name);
                }
            }

            scope = scope.Parent;
        }

        return names;
    }
}
