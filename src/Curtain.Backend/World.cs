namespace Curtain.Backend;

// Where the boss fires from, where the player is, and every live bullet. The
// interpreter owns one of these and the renderer reads it.
public class World
{
    // Where `fire` puts a bullet when it is not fired by another bullet.
    public double SourceX;
    public double SourceY;

    public double PlayerX;
    public double PlayerY;

    public List<Bullet> Bullets;

    // Seconds since the run started.
    public double Time;

    // The playfield, in pixels. Nothing is clipped, so bullets can fly off it.
    public double Width;
    public double Height;

    public World()
    {
        // Defaults for an 800x600 playfield: boss near the top middle, player
        // near the bottom middle.
        SourceX = 400.0;
        SourceY = 120.0;
        PlayerX = 400.0;
        PlayerY = 520.0;

        Width = 800.0;
        Height = 600.0;

        Bullets = new List<Bullet>();
        Time = 0.0;
    }

    // The angle in degrees from a point to the player. Atan2 gives -pi..pi,
    // so convert and wrap into 0..360.
    public double AngleToPlayer(double fromX, double fromY)
    {
        double dx = PlayerX - fromX;
        double dy = PlayerY - fromY;

        double degrees = Math.Atan2(dy, dx) * 180.0 / Math.PI;

        return Normalise(degrees);
    }

    public double DistanceToPlayer(double fromX, double fromY)
    {
        double dx = PlayerX - fromX;
        double dy = PlayerY - fromY;

        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static double Normalise(double degrees)
    {
        double result = degrees % 360.0;

        if (result < 0.0)
        {
            result = result + 360.0;
        }

        return result;
    }

    // Moves every live bullet, then drops the dead ones.
    public void Advance(double seconds)
    {
        Time = Time + seconds;

        foreach (Bullet bullet in Bullets)
        {
            if (bullet.IsAlive)
            {
                bullet.Advance(seconds);
            }
        }

        RemoveDeadBullets();
    }

    private void RemoveDeadBullets()
    {
        // Walking backwards means removing an item does not shuffle the ones
        // we have not looked at yet.
        for (int i = Bullets.Count - 1; i >= 0; i--)
        {
            if (!Bullets[i].IsAlive)
            {
                // Note when it vanished so the trace stops drawing it there.
                if (Bullets[i].Track != null)
                {
                    Bullets[i].Track!.DeathTime = Time;
                }

                Bullets.RemoveAt(i);
            }
        }
    }

    public int CountAlive()
    {
        int count = 0;

        foreach (Bullet bullet in Bullets)
        {
            if (bullet.IsAlive)
            {
                count = count + 1;
            }
        }

        return count;
    }
}
