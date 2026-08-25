namespace Curtain.Analysis;

// The types a Curtain expression can have. Angle and Duration are NOT Number,
// so `fire bullet { angle: 120 }` is an error.
// Unknown means we already reported an error and should not report another.
public enum CurtainType
{
    Unknown,
    Number,
    Angle,
    Duration,
    Color,
    Bool,
    String
}

public static class CurtainTypeExtensions
{
    // How the type is written inside an error message.
    public static string Display(this CurtainType type)
    {
        switch (type)
        {
            case CurtainType.Number: return "a number";
            case CurtainType.Angle: return "an angle";
            case CurtainType.Duration: return "a duration";
            case CurtainType.Color: return "a colour";
            case CurtainType.Bool: return "a true/false value";
            case CurtainType.String: return "a string";
            default: return "an unknown value";
        }
    }

    // The unit suffix, or null for types that do not have one.
    public static string? UnitSuffix(this CurtainType type)
    {
        switch (type)
        {
            case CurtainType.Angle: return "deg";
            case CurtainType.Duration: return "s";
            default: return null;
        }
    }
}
