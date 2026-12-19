namespace ToggleBroom;
internal sealed class Switches
{
    public bool Walk, Sweep;
    bool lastWalk, lastSweep, focused;
    public void Stop() => Walk = Sweep = false;
    public void Tick(bool focus, bool blocked, bool escape, bool walk, bool sweep)
    {
        if (blocked || (focus && escape)) Stop();
        else if (focus && focused)
        {
            if (walk && !lastWalk) Walk = !Walk;
            if (sweep && !lastSweep) Sweep = !Sweep;
        }
        focused = focus;
        lastWalk = walk;
        lastSweep = sweep;
    }
}
