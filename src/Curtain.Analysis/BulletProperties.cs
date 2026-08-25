namespace Curtain.Analysis;

// The properties a bullet is allowed to have, and the type each one wants.
public static class BulletProperties
{
    private static readonly Dictionary<string, CurtainType> Table =
        new Dictionary<string, CurtainType>
        {
            { "speed", CurtainType.Number },
            { "angle", CurtainType.Angle },
            { "color", CurtainType.Color },
            { "radius", CurtainType.Number },
            { "damage", CurtainType.Number },
            { "lifetime", CurtainType.Duration }
        };

    public static bool IsKnown(string name)
    {
        return Table.ContainsKey(name);
    }

    // The type this property expects. Only call it when IsKnown said true.
    public static CurtainType TypeOf(string name)
    {
        CurtainType type;
        if (Table.TryGetValue(name, out type))
        {
            return type;
        }

        return CurtainType.Unknown;
    }

    public static List<string> AllNames()
    {
        return new List<string>(Table.Keys);
    }

    // Starting value for a property nobody set.
    public static double DefaultNumber(string name)
    {
        switch (name)
        {
            case "speed": return 100.0;
            case "radius": return 4.0;
            case "damage": return 1.0;
            case "lifetime": return 10.0;
            default: return 0.0;
        }
    }
}
