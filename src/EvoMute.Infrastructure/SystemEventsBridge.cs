using Microsoft.Win32;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

/// <summary>Releases the audio before sleep, sign-out and a user switch, and continues afterwards.</summary>
public sealed class SystemEventsBridge : IDisposable
{
    private readonly IEvoMuteController _controller;

    public SystemEventsBridge(IEvoMuteController controller)
    {
        _controller = controller;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                _controller.Suspend(SuspendReason.Sleep);
                break;
            case PowerModes.Resume:
                _controller.Resume(SuspendReason.Sleep);
                break;
        }
    }

    // Windows may kill the process right after this event, so audio must be restored inside it.
    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        _controller.Suspend(SuspendReason.SessionEnding);

        // Windows does not report a cancelled sign-out. If this process is still here, continue listening.
        _ = Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(_ => _controller.Resume(SuspendReason.SessionEnding), TaskScheduler.Default);
    }

    // The mute flag of an output is shared by all users, so a switched-out session must not hold it.
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect:
                _controller.Suspend(SuspendReason.SwitchedAway);
                break;
            case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect:
                _controller.Resume(SuspendReason.SwitchedAway);
                break;
        }
    }
}
