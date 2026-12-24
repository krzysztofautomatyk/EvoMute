namespace EvoMute.Core;

/// <summary>
/// Notices a worker thread that stopped going round. It counts its own looks, not elapsed time: a timer stands still
/// while the computer sleeps, so waking up is not mistaken for a hang.
/// </summary>
public sealed class StallMonitor(Func<long> heartbeat, int limit, Action stalled)
{
    private long _last = -1;
    private int _missed;
    private bool _reported;

    /// <summary>Call at a steady interval, from one thread at a time.</summary>
    public void Check()
    {
        var beat = heartbeat();
        if (beat != _last)
        {
            _last = beat;
            _missed = 0;
            return;
        }

        if (!_reported && ++_missed >= limit)
        {
            _reported = true;
            stalled();
        }
    }
}
