using Microsoft.Win32;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

/// <summary>Releases the audio before sleep, sign-out and a user switch, and continues afterwards.</summary>
public sealed class SystemEventsBridge : IDisposable
{
    private readonly Lock _gate = new();
    private readonly IEvoMuteController _controller;
    private CancellationTokenSource? _sessionEndResume;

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
        CancelSessionEndResume();
    }

    private void CancelSessionEndResume()
    {
        CancellationTokenSource? previous;
        lock (_gate)
        {
            previous = _sessionEndResume;
            _sessionEndResume = null;
        }

        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }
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
        CancellationTokenSource? previous;
        var current = new CancellationTokenSource();
        lock (_gate)
        {
            previous = _sessionEndResume;
            _sessionEndResume = current;
        }

        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }

        var token = current.Token;
        _ = Task.Delay(TimeSpan.FromSeconds(60), token)
            .ContinueWith(_ => _controller.Resume(SuspendReason.SessionEnding), token,
                TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    // The mute flag of an output is shared by all users, so a switched-out or locked session must not hold it.
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLock:
                _controller.Suspend(SuspendReason.SwitchedAway);
                break;
            case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect or SessionSwitchReason.SessionUnlock:
                _controller.Resume(SuspendReason.SwitchedAway);
                break;
        }
    }
}
