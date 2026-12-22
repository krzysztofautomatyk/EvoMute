using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

/// <summary>How a coordinator status is shown to the user.</summary>
public static class StatusPresentation
{
    public static string Text(CoordinatorStatus status) => status is { State: EvoMuteState.Disabled, SuspendedBy: { } application }
        ? Strings.Format("State.Suspended", application)
        : status is { State: EvoMuteState.Disabled, Paused: true } ? Strings.Get("State.Paused")
        : Strings.Get(status.Reason == MuteReason.Manual ? "State.ManualMuted"
            : status.Reason == MuteReason.HeadsetCallMode ? "State.CallMuted"
            : status is { State: EvoMuteState.Standby, InCall: true } ? "State.InCall"
            : status is { State: EvoMuteState.Standby, Trigger: MuteTrigger.HeadsetCallMode } ? "State.CallStandby"
            : status is { State: EvoMuteState.Muted, Mode: MuteMode.AudioDucking } ? "State.Lowered"
            : "State." + status.State);
}
