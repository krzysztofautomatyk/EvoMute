using CommunityToolkit.Mvvm.Input;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Desktop.ViewModels;

/// <summary>The questions of the first start: when to mute, which devices, a test, ready.</summary>
public sealed partial class SettingsViewModel
{
    private const int LastStep = 4;

    private bool _tested;
    private bool _quiet;
    private bool _returned;

    /// <summary>1 to 4 while the questions are shown, 0 otherwise.</summary>
    public int OnboardingStep
    {
        get;
        private set
        {
            field = value;
            OnPropertyChanged(string.Empty);
        }
    }

    public bool IsOnboarding => OnboardingStep > 0;

    public bool ShowPages => !IsOnboarding;

    public bool OnboardingAtScenario => OnboardingStep == 1;

    public bool OnboardingAtDevices => OnboardingStep == 2;

    public bool OnboardingAtTest => OnboardingStep == 3;

    public bool OnboardingAtEnd => OnboardingStep == LastStep;

    public bool ScenarioDone => OnboardingStep > 1;

    public bool DevicesDone => OnboardingStep > 2;

    // Only a sound that went and came back is a passed test, not "Next".
    public bool TestDone => OnboardingStep > 3 && _returned;

    public bool OnboardingCanGoBack => OnboardingStep > 1;

    public bool OnboardingCanSkip => IsOnboarding && !OnboardingAtEnd;

    public string OnboardingTitle => IsOnboarding ? Strings.Get("Onboarding.Title." + OnboardingStep) : "";

    public string OnboardingProgress => Strings.Format("Onboarding.Progress", OnboardingStep, LastStep);

    public string OnboardingNextText => Strings.Get(OnboardingAtEnd ? "Onboarding.Finish" : "Onboarding.Next");

    /// <summary>What to do to see it work, for the chosen mode.</summary>
    public string FirstRunText => Strings.Get("FirstRun." + Operating);

    public OperatingMode Operating => OperatingModes.Of(Shown);

    // One property each, because a radio button needs a yes or no.
    public bool OperatingDictation
    {
        get => Operating == OperatingMode.Dictation;
        set => Choose(value, OperatingMode.Dictation);
    }

    public bool OperatingAlways
    {
        get => Operating == OperatingMode.Always;
        set => Choose(value, OperatingMode.Always);
    }

    public bool OperatingHeadset
    {
        get => Operating == OperatingMode.Headset;
        set => Choose(value, OperatingMode.Headset);
    }

    /// <summary>Empty before the test, then whether the sound is quiet now or back.</summary>
    public string TestText { get; private set; } = "";

    [RelayCommand]
    private void OnboardingBack() => OnboardingStep = Math.Max(1, OnboardingStep - 1);

    [RelayCommand]
    private void OnboardingNext()
    {
        if (OnboardingAtEnd)
        {
            OnboardingSkip();
        }
        else
        {
            OnboardingStep++;
        }
    }

    /// <summary>Keeps what was chosen so far; the questions do not come back by themselves.</summary>
    [RelayCommand]
    private void OnboardingSkip()
    {
        Apply(s => s with { OnboardingPending = false });
        OnboardingStep = 0;
    }

    /// <summary>From Settings. Changes nothing until the user does.</summary>
    [RelayCommand]
    private void StartOnboarding()
    {
        (_tested, _returned, TestText) = (false, false, "");
        OnboardingStep = 1;
    }

    [RelayCommand]
    private void OnboardingTest()
    {
        (_tested, _quiet) = (true, false);
        Set(TestText, "", v => TestText = v, nameof(TestText));
        TestMute();
    }

    private void Choose(bool chosen, OperatingMode mode)
    {
        if (chosen && mode != Operating)
        {
            Apply(s => OperatingModes.With(s, mode));
        }
    }

    // What the engine reports, not what the button hoped for.
    private void RefreshOnboarding(CoordinatorStatus status)
    {
        if (!_tested)
        {
            return;
        }

        if (status.Problem == StatusProblem.NoOutput)
        {
            Set(TestText, Strings.Get("Problem.NoOutput"), v => TestText = v, nameof(TestText));
            _tested = false;
            return;
        }

        var quiet = status.State is EvoMuteState.Muted or EvoMuteState.ReleasePending or EvoMuteState.Restoring;
        _quiet |= quiet;
        var pending = status is { RestorePending: true, WaitsForApplication: false };
        var text = quiet ? Strings.Get("Onboarding.TestQuiet")
            : pending ? Strings.Get("Recovery.Pending")
            : _quiet ? Strings.Get("Onboarding.TestBack")
            : ""; // not muted yet
        _returned |= _quiet && !quiet && !pending;
        Set(TestText, text, v => TestText = v, nameof(TestText));
    }
}
