namespace EvoMute.Core;

/// <summary>
/// Loudspeakers can keep the program busy with itself: it mutes, the silence restores, the returning sound reaches the
/// microphone and it mutes again, within the fade and the activation time. A person who speaks in pauses does not start
/// again this soon after every one of them.
/// </summary>
public sealed class SpeakerLoopGuard
{
    /// <summary>Mutes in a row, each right after the sound came back.</summary>
    public const int Limit = 4;

    public static readonly TimeSpan RightAfter = TimeSpan.FromMilliseconds(700);
    public static readonly TimeSpan Break = TimeSpan.FromMinutes(2);

    private TimeSpan? _restored;
    private TimeSpan? _pausedUntil;
    private int _inARow;

    public bool IsPaused(TimeSpan now) => now < _pausedUntil;

    /// <summary>The sound starts to come back after a mute for speech.</summary>
    public void Restored(TimeSpan now) => _restored = now;

    /// <summary>A mute for speech begins.</summary>
    /// <returns>True when this one shows a loop; muting for speech takes a break then.</returns>
    public bool Muted(TimeSpan now)
    {
        _inARow = _restored is { } restored && now - restored <= RightAfter ? _inARow + 1 : 0;
        _restored = null;
        if (_inARow < Limit)
        {
            return false;
        }

        _inARow = 0;
        _pausedUntil = now + Break;
        return true;
    }

    /// <summary>Another output or other settings: what was seen says nothing about them.</summary>
    public void Reset()
    {
        _restored = null;
        _pausedUntil = null;
        _inARow = 0;
    }
}
