namespace LibMpvSharp.Avalonia;

// Accessed only under the frame mailbox lock.
internal sealed class SkiaFrameClock(bool wayland)
{
    private const int IdleGraceTicks = 30;
    // Allow a 60 Hz refresh plus scheduling jitter before nudging a stalled compositor.
    private const int WakeAfterMs = 20;
    private long _lastTake;
    private bool _active;
    private bool _wakeScheduled;
    private int _idleTicks;

    public void Taken(long now)
    {
        _lastTake = now;
        _idleTicks = 0;
    }

    // Return a one-shot wait timeout for the producer. Replacing a queued frame
    // must not extend the deadline or forget that the last tick was empty.
    public int Publish(long now, out bool wake)
    {
        wake = !_active && TryScheduleWake();
        // An empty tick may have consumed the last wl_surface.frame callback.
        // Keep the animation registered so a normal tick still takes the fast path.
        var check = wayland && _active && !_wakeScheduled && _idleTicks > 0;
        return check ? (int)Math.Max(0, WakeAfterMs - (now - _lastTake)) : Timeout.Infinite;
    }

    public bool TryScheduleWake()
    {
        if (_wakeScheduled) return false;
        _wakeScheduled = true;
        return true;
    }

    public bool OnWake(bool hasFrame)
    {
        _wakeScheduled = false;
        if (!hasFrame) return false;
        _active = true;
        _idleTicks = 0;
        return true;
    }

    public bool Tick(bool hasFrame)
    {
        if (hasFrame) _idleTicks = 0;
        else if (++_idleTicks >= IdleGraceTicks) _active = false;
        return _active;
    }
}
