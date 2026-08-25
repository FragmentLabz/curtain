namespace Curtain.Backend;

// A record of one bullet appearing, written down the moment `fire` ran. Lets
// tests check what a pattern produced without a screen.
public class SpawnEvent
{
    public double Time;
    public string BulletType;
    public double X;
    public double Y;
    public double Angle;
    public double Speed;
    public string Color;

    public SpawnEvent(double time, string bulletType, Bullet bullet)
    {
        Time = time;
        BulletType = bulletType;
        X = bullet.X;
        Y = bullet.Y;
        Angle = bullet.Angle;
        Speed = bullet.Speed;
        Color = bullet.Color.ToString();
    }
}

// What came out of a run.
public class RunResult
{
    public List<SpawnEvent> Spawns = new List<SpawnEvent>();

    // The full flight of every bullet, only when the run recorded it.
    public List<BulletTrack> Tracks = new List<BulletTrack>();

    // Highest number of bullets alive at the same time.
    public int PeakBullets;

    public int BulletsAliveAtEnd;
    public int FramesRun;
    public double ElapsedSeconds;

    // True if the pattern ran to its end rather than hitting the time limit.
    public bool FinishedNaturally;

    // Runtime problems the analyser could not catch, currently only runaway
    // recursion.
    public List<string> Errors = new List<string>();
}
