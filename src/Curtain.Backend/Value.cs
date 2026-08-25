using Curtain.Analysis;
using Curtain.Core.Syntax;

namespace Curtain.Backend;

// One runtime value: a number, angle, duration, colour, bool or string, plus
// which of those it is. A struct rather than a class so arithmetic does not
// allocate. Angles are always degrees and durations always seconds.
public readonly struct Value
{
    public readonly CurtainType Kind;

    // Used for Number, Angle and Duration. The Kind says how to read it.
    public readonly double Number;

    public readonly ColorValue Color;
    public readonly bool Bool;
    public readonly string Text;

    private Value(CurtainType kind, double number, ColorValue color, bool boolean, string text)
    {
        Kind = kind;
        Number = number;
        Color = color;
        Bool = boolean;
        Text = text;
    }

    private static readonly ColorValue White = new ColorValue(255, 255, 255);

    public static Value FromNumber(double value)
    {
        return new Value(CurtainType.Number, value, White, false, string.Empty);
    }

    public static Value FromAngle(double degrees)
    {
        return new Value(CurtainType.Angle, degrees, White, false, string.Empty);
    }

    public static Value FromDuration(double seconds)
    {
        return new Value(CurtainType.Duration, seconds, White, false, string.Empty);
    }

    public static Value FromColor(ColorValue color)
    {
        return new Value(CurtainType.Color, 0.0, color, false, string.Empty);
    }

    public static Value FromBool(bool value)
    {
        return new Value(CurtainType.Bool, 0.0, White, value, string.Empty);
    }

    public static Value FromString(string text)
    {
        return new Value(CurtainType.String, 0.0, White, false, text);
    }

    // `player` and anything else with no real type.
    public static Value Nothing()
    {
        return new Value(CurtainType.Unknown, 0.0, White, false, string.Empty);
    }

    // Same kind, different number: angle + angle stays an angle.
    public static Value SameKindAs(Value template, double number)
    {
        return new Value(template.Kind, number, template.Color, template.Bool, template.Text);
    }

    public override string ToString()
    {
        switch (Kind)
        {
            case CurtainType.Angle: return Number.ToString("0.##") + "deg";
            case CurtainType.Duration: return Number.ToString("0.###") + "s";
            case CurtainType.Color: return Color.ToString();
            case CurtainType.Bool: return Bool ? "true" : "false";
            case CurtainType.String: return Text ?? string.Empty;
            default: return Number.ToString("0.####");
        }
    }
}
