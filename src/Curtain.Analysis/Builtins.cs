namespace Curtain.Analysis;

// The functions Curtain gives you for free.
public class BuiltinFunction
{
    public string Name;
    public List<CurtainType> Parameters;
    public CurtainType ReturnType;

    public BuiltinFunction(string name, List<CurtainType> parameters, CurtainType returnType)
    {
        Name = name;
        Parameters = parameters;
        ReturnType = returnType;
    }
}

public static class Builtins
{
    // Unknown as a parameter type means the argument is not checked.
    private static readonly Dictionary<string, BuiltinFunction> Table = Build();

    private static Dictionary<string, BuiltinFunction> Build()
    {
        Dictionary<string, BuiltinFunction> table = new Dictionary<string, BuiltinFunction>();

        table.Add("angle_to", new BuiltinFunction(
            "angle_to",
            new List<CurtainType> { CurtainType.Unknown },
            CurtainType.Angle));

        table.Add("distance_to", new BuiltinFunction(
            "distance_to",
            new List<CurtainType> { CurtainType.Unknown },
            CurtainType.Number));

        table.Add("random", new BuiltinFunction(
            "random",
            new List<CurtainType> { CurtainType.Number, CurtainType.Number },
            CurtainType.Number));

        table.Add("sin", new BuiltinFunction(
            "sin",
            new List<CurtainType> { CurtainType.Angle },
            CurtainType.Number));

        table.Add("cos", new BuiltinFunction(
            "cos",
            new List<CurtainType> { CurtainType.Angle },
            CurtainType.Number));

        return table;
    }

    public static bool IsBuiltin(string name)
    {
        return Table.ContainsKey(name);
    }

    public static BuiltinFunction? Find(string name)
    {
        BuiltinFunction? found;
        if (Table.TryGetValue(name, out found))
        {
            return found;
        }

        return null;
    }

    public static List<string> AllNames()
    {
        return new List<string>(Table.Keys);
    }
}
