namespace Curtain.Backend;

// One straight stretch of a bullet's flight. Between course changes the
// position is just x = X + cos(Angle) * Speed * (t - Time), so only the
// moments where something changed get written down.
public class Segment
{
    public double Time;
    public double X;
    public double Y;
    public double Angle;
    public double Speed;

    public Segment(double time, double x, double y, double angle, double speed)
    {
        Time = time;
        X = x;
        Y = y;
        Angle = angle;
        Speed = speed;
    }
}

// The whole flight of one bullet, start to finish.
public class BulletTrack
{
    public string TypeName;
    public string Color;
    public double Radius;

    // When the bullet was removed, or -1 if it was still alive at the end.
    public double DeathTime;

    public List<Segment> Segments = new List<Segment>();

    public BulletTrack(string typeName, string color, double radius)
    {
        TypeName = typeName;
        Color = color;
        Radius = radius;
        DeathTime = -1.0;
    }

    // Only adds a segment if the course actually changed. `turn` nudges the
    // angle every frame, so without this a homing bullet records one per frame.
    public void RecordIfChanged(double time, double x, double y, double angle, double speed)
    {
        if (Segments.Count > 0)
        {
            Segment last = Segments[Segments.Count - 1];

            bool sameAngle = Math.Abs(last.Angle - angle) < 0.01;
            bool sameSpeed = Math.Abs(last.Speed - speed) < 0.01;

            if (sameAngle && sameSpeed)
            {
                return;
            }
        }

        Segments.Add(new Segment(time, x, y, angle, speed));
    }
}
