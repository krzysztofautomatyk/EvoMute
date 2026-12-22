namespace VoiceMute.Core;

public enum VoiceMuteState
{
    Disabled,
    Listening,
    SpeechDetected,
    Muted,
    ReleasePending,
    Restoring,
    DeviceUnavailable,
    Error,

    /// <summary>Enabled, but the microphone stays closed until another application uses one.</summary>
    Standby,
}

public enum MuteReason
{
    Speech,
    Manual,

    /// <summary>A Bluetooth headset is in call mode (HFP) because an application uses its microphone.</summary>
    HeadsetCallMode,
}

/// <summary>What the caller must do to the audio output after a transition.</summary>
public enum MuteCommand
{
    None,
    Mute,
    BeginRestore,
    RestoreNow,
}

/// <summary>
/// Pure and deterministic: time is measured in processed audio, never read from a clock.
/// Not thread-safe by design; only the coordinator's worker thread may call it.
/// </summary>
public sealed class VoiceMuteStateMachine
{
    /// <summary>A sound shorter than this was hardly a sentence: a breath, a cough, a bump.</summary>
    private const double BriefSoundMs = 300;
    private const int BriefReleaseMs = 400;

    private bool _enabled;
    private bool _deviceReady;
    private bool _faulted;
    private bool _standby;
    private bool _waitForSilence;
    private bool _manualHold;
    private bool _callHold;
    private double _voicedMs;
    private double _silentMs;
    private double _soundMs;

    public VoiceMuteState State { get; private set; } = VoiceMuteState.Disabled;

    public MuteReason Reason =>
        _manualHold ? MuteReason.Manual : _callHold ? MuteReason.HeadsetCallMode : MuteReason.Speech;

    /// <summary>True while something other than speech holds the mute; speech and silence are then ignored.</summary>
    public bool IsHeld => Reason != MuteReason.Speech;

    public int ActivationMs { get; set; } = 60;

    public int ReleaseMs { get; set; } = 1200;

    private bool IsHolding => State is VoiceMuteState.Muted or VoiceMuteState.ReleasePending or VoiceMuteState.Restoring;

    private VoiceMuteState Resting =>
        !_enabled ? VoiceMuteState.Disabled
        : _faulted ? VoiceMuteState.Error
        : _standby ? VoiceMuteState.Standby
        : !_deviceReady ? VoiceMuteState.DeviceUnavailable
        : VoiceMuteState.Listening;

    public MuteCommand Enable()
    {
        _enabled = true;
        return IsHolding ? MuteCommand.None : Rest();
    }

    public MuteCommand Disable()
    {
        _enabled = false;
        _faulted = false;
        return Abort();
    }

    public MuteCommand DeviceReady()
    {
        _deviceReady = true;
        _standby = false;
        _faulted = false;
        return IsHolding ? MuteCommand.None : Rest();
    }

    public MuteCommand DeviceLost()
    {
        _deviceReady = false;
        return IsHeld ? MuteCommand.None : Abort();
    }

    public MuteCommand EnterStandby()
    {
        _standby = true;
        _faulted = false;
        return DeviceLost();
    }

    public MuteCommand LeaveStandby()
    {
        _standby = false;
        return IsHolding ? MuteCommand.None : Rest();
    }

    public MuteCommand Fault()
    {
        _faulted = true;
        return Abort();
    }

    /// <summary>Mutes until released. A manual and a call mode hold can exist at the same time.</summary>
    public MuteCommand Hold(MuteReason reason)
    {
        var alreadyMuted = State is VoiceMuteState.Muted or VoiceMuteState.ReleasePending;
        SetHold(reason, true);
        State = VoiceMuteState.Muted;
        return alreadyMuted ? MuteCommand.None : MuteCommand.Mute;
    }

    /// <summary>Ends one hold; audio returns when no other is left.</summary>
    public MuteCommand ReleaseHold(MuteReason reason)
    {
        if (!IsHeld)
        {
            return MuteCommand.None;
        }

        SetHold(reason, false);
        return IsHeld ? MuteCommand.None : BeginRestore();
    }

    /// <summary>The user wants to hear audio now, whatever holds the mute.</summary>
    public MuteCommand Release()
    {
        if (State is not (VoiceMuteState.Muted or VoiceMuteState.ReleasePending))
        {
            return MuteCommand.None;
        }

        // Otherwise the sentence being spoken right now would mute again at once.
        _waitForSilence = !IsHeld;
        ClearHolds();
        return BeginRestore();
    }

    private MuteCommand BeginRestore()
    {
        _silentMs = 0;
        State = VoiceMuteState.Restoring;
        return MuteCommand.BeginRestore;
    }

    private void SetHold(MuteReason reason, bool value)
    {
        if (reason == MuteReason.Manual)
        {
            _manualHold = value;
        }
        else
        {
            _callHold = value;
        }
    }

    private void ClearHolds() => (_manualHold, _callHold) = (false, false);

    public MuteCommand RestoreCompleted() => State == VoiceMuteState.Restoring ? Rest() : MuteCommand.None;

    /// <param name="evidence">How much of a voiced frame counts towards <see cref="ActivationMs"/>; below 1 for uncertain speech.</param>
    public MuteCommand ProcessFrame(bool voiced, double frameMs, double evidence = 1)
    {
        if (!_enabled || !_deviceReady || IsHeld)
        {
            return MuteCommand.None;
        }

        if (_waitForSilence)
        {
            // One quiet frame is only the gap between two words, so a whole pause is required.
            _silentMs = voiced ? 0 : _silentMs + frameMs;
            if (_silentMs >= ReleaseMs)
            {
                _waitForSilence = false;
                _silentMs = 0;
            }

            return MuteCommand.None;
        }

        switch (State)
        {
            case VoiceMuteState.Listening or VoiceMuteState.SpeechDetected when voiced:
                _voicedMs += frameMs * evidence;
                _soundMs += frameMs;
                if (_voicedMs < ActivationMs)
                {
                    State = VoiceMuteState.SpeechDetected;
                    return MuteCommand.None;
                }

                return EnterMuted();

            case VoiceMuteState.SpeechDetected:
                return Rest();

            case VoiceMuteState.Muted or VoiceMuteState.ReleasePending when voiced:
                _silentMs = 0;
                _soundMs += frameMs;
                State = VoiceMuteState.Muted;
                return MuteCommand.None;

            case VoiceMuteState.Muted or VoiceMuteState.ReleasePending:
                _silentMs += frameMs;
                State = VoiceMuteState.ReleasePending;
                if (_silentMs < (_soundMs < BriefSoundMs ? Math.Min(BriefReleaseMs, ReleaseMs) : ReleaseMs))
                {
                    return MuteCommand.None;
                }

                State = VoiceMuteState.Restoring;
                return MuteCommand.BeginRestore;

            // The user resumed the sentence: no activation delay the second time.
            case VoiceMuteState.Restoring when voiced:
                _soundMs = BriefSoundMs;
                return EnterMuted();

            default:
                return MuteCommand.None;
        }
    }

    private MuteCommand EnterMuted()
    {
        _voicedMs = 0;
        _silentMs = 0;
        State = VoiceMuteState.Muted;
        return MuteCommand.Mute;
    }

    private MuteCommand Abort()
    {
        var command = IsHolding ? MuteCommand.RestoreNow : MuteCommand.None;
        ClearHolds();
        Rest();
        return command;
    }

    private MuteCommand Rest()
    {
        _soundMs = 0;
        _voicedMs = 0;
        _silentMs = 0;
        State = Resting;
        return MuteCommand.None;
    }
}
