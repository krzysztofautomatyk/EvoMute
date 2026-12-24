using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

/// <summary>What a user interface may ask of the coordinator. All members are thread-safe.</summary>
public interface IEvoMuteController
{
    /// <summary>State or problem changed. Raised on the worker thread.</summary>
    event Action<CoordinatorStatus>? StateChanged;

    /// <summary>Automation wants another profile. Raised on the worker thread.</summary>
    event Action<string>? ProfileRequested;

    CoordinatorStatus Status { get; }

    /// <summary>The sound was muted while this browser records. Raised on the worker thread.</summary>
    event Action<string>? BrowserCallSuspected;

    /// <summary>The answer "yes, this is a call".</summary>
    void TreatBrowserAsCall();

    /// <summary>A minimum level that fits the user's voice, or null without enough speech.</summary>
    Task<int?> CalibrateAsync(TimeSpan duration);

    /// <summary>Listen even if no other application does, so that the microphone can be tried out.</summary>
    bool KeepListening { get; set; }

    void MuteNow();

    void RestoreAudio();

    void TestMute(TimeSpan duration);

    void Suspend(SuspendReason reason);

    void Resume(SuspendReason reason);
}

/// <summary>Start with Windows.</summary>
public interface IStartupRegistration
{
    void Apply(bool enabled);
}

public static class ProductInfo
{
    /// <summary>The version without the commit that was built.</summary>
    public static string Version => Application.ProductVersion.Split('+')[0];
}

internal sealed class CoordinatorController(ApplicationCoordinator coordinator) : IEvoMuteController
{
    public event Action<CoordinatorStatus>? StateChanged
    {
        add => coordinator.StateChanged += value;
        remove => coordinator.StateChanged -= value;
    }

    public event Action<string>? ProfileRequested
    {
        add => coordinator.ProfileRequested += value;
        remove => coordinator.ProfileRequested -= value;
    }

    public event Action<string>? BrowserCallSuspected
    {
        add => coordinator.BrowserCallSuspected += value;
        remove => coordinator.BrowserCallSuspected -= value;
    }

    public CoordinatorStatus Status => coordinator.Status;

    public void TreatBrowserAsCall() => coordinator.TreatBrowserAsCall();

    public Task<int?> CalibrateAsync(TimeSpan duration) => coordinator.CalibrateAsync(duration);

    public bool KeepListening
    {
        get => coordinator.KeepListening;
        set => coordinator.KeepListening = value;
    }

    public void MuteNow() => coordinator.MuteNow();

    public void RestoreAudio() => coordinator.RestoreAudio();

    public void TestMute(TimeSpan duration) => coordinator.TestMute(duration);

    public void Suspend(SuspendReason reason) => coordinator.Suspend(reason);

    public void Resume(SuspendReason reason) => coordinator.Resume(reason);
}

internal sealed class StartupRegistration(StartupManager startup) : IStartupRegistration
{
    // A forgotten test copy would run next to the real program after every sign-in and mute a second time.
    public void Apply(bool enabled) => startup.Apply(enabled && !AppPaths.IsTestCopy);
}
