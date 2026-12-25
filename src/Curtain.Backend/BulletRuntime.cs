using Curtain.Analysis;

namespace Curtain.Backend;

// The parts of firing a bullet that both backends need, kept in one place so
// the tree-walker and the VM cannot drift apart.
public static class BulletRuntime
{
    // A bullet fired by another bullet comes out of that bullet. One fired by
    // a pattern comes out of the boss.
    public static Bullet Spawn(World world, Bullet? firedBy)
    {
        Bullet bullet = new Bullet();

        if (firedBy != null)
        {
            bullet.X = firedBy.X;
            bullet.Y = firedBy.Y;
        }
        else
        {
            bullet.X = world.SourceX;
            bullet.Y = world.SourceY;
        }

        return bullet;
    }

    public static void SetProperty(Bullet bullet, string name, Value value)
    {
        switch (name)
        {
            case "speed": bullet.Speed = value.Number; break;
            case "angle": bullet.Angle = World.Normalise(value.Number); break;
            case "color": bullet.Color = value.Color; break;
            case "radius": bullet.Radius = value.Number; break;
            case "damage": bullet.Damage = value.Number; break;
            case "lifetime": bullet.Lifetime = value.Number; break;
        }
    }

    // Null means the name is not a bullet property, so it is an ordinary
    // variable instead.
    public static Value? GetProperty(Bullet bullet, string name)
    {
        switch (name)
        {
            case "speed": return Value.FromNumber(bullet.Speed);
            case "angle": return Value.FromAngle(bullet.Angle);
            case "color": return Value.FromColor(bullet.Color);
            case "radius": return Value.FromNumber(bullet.Radius);
            case "damage": return Value.FromNumber(bullet.Damage);
            case "lifetime": return Value.FromDuration(bullet.Lifetime);
            default: return null;
        }
    }

    // Where `spread` puts bullet `index` of `count`, across `arc` degrees
    // centred on `from`. The arc is divided into count-1 gaps, not count:
    // seven bullets across 60 degrees are 10 degrees apart, not 8.57.
    //
    // A full circle is different, because its two ends are the same direction.
    // There it is divided into count gaps, or the first and last bullets would
    // land on top of each other.
    public static double SpreadAngle(double count, double arc, double from, double index)
    {
        if (count <= 1.0)
        {
            return World.Normalise(from);
        }

        if (Math.Abs(Math.Abs(arc) - 360.0) < 0.000001)
        {
            double gap = arc / count;

            return World.Normalise(from + gap * (index - (count - 1.0) / 2.0));
        }

        double step = arc / (count - 1.0);

        return World.Normalise(from - arc / 2.0 + step * index);
    }

    // The smaller of the two ways round: 350deg to 10deg is +20, not -340.
    public static double ShortestTurn(double from, double to)
    {
        double difference = (to - from) % 360.0;

        if (difference > 180.0) difference = difference - 360.0;
        if (difference < -180.0) difference = difference + 360.0;

        return difference;
    }

    // Arithmetic that keeps the unit:
    //   angle + angle  -> angle
    //   angle * number -> angle
    //   angle / angle  -> number   (the units cancel)
    public static Value Arithmetic(Value a, BinaryKind op, Value b)
    {
        double left = a.Number;
        double right = b.Number;
        double result;

        switch (op)
        {
            case BinaryKind.Add: result = left + right; break;
            case BinaryKind.Subtract: result = left - right; break;
            case BinaryKind.Multiply: result = left * right; break;
            case BinaryKind.Divide: result = right == 0.0 ? 0.0 : left / right; break;
            case BinaryKind.Modulo: result = right == 0.0 ? 0.0 : left % right; break;
            default: result = 0.0; break;
        }

        bool sameUnit = a.Kind == b.Kind;
        bool carriesUnit = a.Kind == CurtainType.Angle || a.Kind == CurtainType.Duration;

        if (op == BinaryKind.Divide && sameUnit && carriesUnit)
        {
            return Value.FromNumber(result);
        }

        // Whichever side carries the unit is the one the answer takes.
        Value template = a.Kind == CurtainType.Number ? b : a;

        return Value.SameKindAs(template, result);
    }

    public static bool AreEqual(Value a, Value b)
    {
        if (a.Kind == CurtainType.Bool || b.Kind == CurtainType.Bool)
        {
            return a.Bool == b.Bool;
        }

        if (a.Kind == CurtainType.Color && b.Kind == CurtainType.Color)
        {
            return a.Color.Equals(b.Color);
        }

        if (a.Kind == CurtainType.String && b.Kind == CurtainType.String)
        {
            return a.Text == b.Text;
        }

        return Math.Abs(a.Number - b.Number) < 0.000001;
    }
}

// The arithmetic operators. Both backends map onto these.
public enum BinaryKind
{
    Add, Subtract, Multiply, Divide, Modulo
}
