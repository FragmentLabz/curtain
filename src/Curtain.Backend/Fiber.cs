namespace Curtain.Backend;

// One independently running script. A block runs as an IEnumerator<double>
// that yields the number of seconds it wants to wait, so the scheduler can
// pause it and come back to it later.
public class Fiber
{
    // Filled in a moment after construction: the iterator needs the fiber and
    // the fiber needs the iterator, so one of them is assigned late.
    public IEnumerator<double> Steps = null!;

    // World time at which this fiber should be resumed.
    public double WakeAt;

    public bool Finished;

    // The bullet this fiber belongs to, for `on spawn`. Null for patterns.
    public Bullet? Self;

    // Set to false by `despawn`. Every loop checks it so the script unwinds
    // instead of running on inside a bullet that is gone.
    public bool Running;

    public Fiber(double wakeAt, Bullet? self)
    {
        WakeAt = wakeAt;
        Finished = false;
        Self = self;
        Running = true;
    }

    // Resumes the script. Returns false once it has run to the end.
    public bool Advance(double now)
    {
        if (Finished)
        {
            return false;
        }

        bool hasMore = Steps.MoveNext();

        if (!hasMore)
        {
            Finished = true;
            return false;
        }

        double requestedWait = Steps.Current;

        if (requestedWait < 0.0)
        {
            requestedWait = 0.0;
        }

        WakeAt = now + requestedWait;
        return true;
    }
}
