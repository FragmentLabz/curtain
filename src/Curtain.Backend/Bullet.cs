using Curtain.Core.Syntax;

namespace Curtain.Backend;

// One bullet on screen. Position is in pixels, Angle in degrees, Speed in
// pixels per second.
public class Bullet
{
    // Which `bullet` declaration this came from, null for `fire bullet { ... }`.
    public string? TypeName;

    public double X;
    public double Y;
    public double Angle;
    public double Speed;
    public double Radius;
    public double Damage;
    public double Lifetime;
    public ColorValue Color;

    // Set by `despawn` or when the bullet outlives its lifetime. The world
    // sweeps dead bullets out at the end of each frame.
    public bool IsAlive;

    // How long this bullet has existed, in seconds.
    public double Age;

    // Where this bullet has been. Null when the run is not recording.
    public BulletTrack? Track;

    public Bullet()
    {
        TypeName = null;
        X = 0.0;
        Y = 0.0;
        Angle = 0.0;
        Speed = 100.0;
        Radius = 4.0;
        Damage = 1.0;
        Lifetime = 10.0;
        Color = new ColorValue(255, 255, 255);
        IsAlive = true;
        Age = 0.0;
        Track = null;
    }

    // Records the current course, if anybody is recording.
    public void RecordCourse(double time)
    {
        if (Track != null)
        {
            Track.RecordIfChanged(time, X, Y, Angle, Speed);
        }
    }

    // Moves the bullet one frame's worth along the way it is facing. Screen
    // coordinates, so Y grows downwards: 0 degrees is right, 90 is down.
    public void Advance(double seconds)
    {
        double radians = Angle * Math.PI / 180.0;

        X = X + Math.Cos(radians) * Speed * seconds;
        Y = Y + Math.Sin(radians) * Speed * seconds;

        Age = Age + seconds;

        if (Age >= Lifetime)
        {
            IsAlive = false;
        }
    }
}
