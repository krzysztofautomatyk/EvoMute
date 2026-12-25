using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace EvoMute.Core;

public enum StatusProblem
{
    None,
    NoMicrophone,
    MicrophoneAccessDenied,
    MicrophoneFailed,
    InternalError,
    NoOutput,

    /// <summary>A headset microphone has been in use, and audio muted, for a very long time.</summary>
    LongMute,

    /// <summary>The loudspeakers keep setting off the muting, which therefore takes a break.</summary>
    SpeakerLoop,
}

[Flags]
public enum SuspendReason
{
    None = 0,
    Sleep = 1,
    SessionEnding = 2,
    SwitchedAway = 4,

    /// <summary>An application with a suspend rule runs.</summary>
    Application = 8,

    /// <summary>The user paused EvoMute; not saved, so it ends with the program.</summary>
    User = 16,

    /// <summary>A new version is about to be installed.</summary>
    Update = 32,
}

/// <summary>One mute period, for the settings window and the log.</summary>
public sealed record MuteEvent(DateTimeOffset Start, MuteReason Reason, float Probability, float LevelDb, string Microphone)
{
    /// <summary>Null while still muted.</summary>
    public TimeSpan? Duration { get; init; }
}

public sealed record CoordinatorStatus(
    EvoMuteState State,
    MuteReason Reason,
    StatusProblem Problem,
    AudioDeviceInfo? Microphone,
    float Level,
    float SpeechProbability,
    bool IsSpeech,
    MuteMode Mode,
    MuteTrigger Trigger,
    IReadOnlyList<MuteEvent> RecentMutes,
    bool InCall = false,
    string? SuspendedBy = null,
    bool Paused = false,
    int MutedApplications = 0,
    bool RestorePending = false,
    string? Browser = null)
{
    /// <summary>
    /// With <see cref="RestorePending"/>: only applications that are closed still carry a change, and their next start undoes it.
    /// </summary>
    public bool WaitsForApplication { get; init; }
}

/// <summary>Turns speech probabilities into a voiced/unvoiced decision with hysteresis.</summary>
public static class SpeechGate
{
    private const double Hysteresis = 0.15;
    private const double ClearMargin = 0.2;
    private const double UncertainEvidence = 0.5;

    public static double Threshold(double sensitivity) => 1 - sensitivity;

    /// <summary>
    /// Faint noises reach a middling probability for two or three frames, real speech rises above it at once.
    /// Uncertain frames therefore count half, so that they need twice the time to mute.
    /// </summary>
    public static double Evidence(float probability, double sensitivity) =>
        probability >= Math.Min(0.95, Threshold(sensitivity) + ClearMargin) ? 1 : UncertainEvidence;

    public static float ToDb(float rms) => 20 * MathF.Log10(Math.Max(rms, 1e-6f));

    public static bool IsVoiced(float probability, double sensitivity, bool wasVoiced)
    {
        var threshold = Threshold(sensitivity);
        return probability >= (wasVoiced ? Math.Max(0.03, threshold - Hysteresis) : threshold);
    }
}

/// <summary>
/// Owns the worker thread on which every state change, detector call and volume change happens.
/// All public members are thread-safe; none blocks except <see cref="Suspend"/> and <see cref="Dispose"/>.
/// </summary>
public sealed class ApplicationCoordinator : IDisposable
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan FastTickInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>The link is silent for about 0.3 s while the profile changes.</summary>
    private static readonly TimeSpan ProfileSettleTime = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan FadeInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(3);

    /// <summary>A Bluetooth headset needs seconds to open its voice link.</summary>
    private static readonly TimeSpan FirstSampleTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettleInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SummaryInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan StandbyDelay = TimeSpan.FromSeconds(3);
    private static readonly int[] RetrySeconds = [3, 6, 12, 30];
    private const int MaxRecentMutes = 10;
    private static readonly TimeSpan BrowserQuestionPause = TimeSpan.FromMinutes(10);
    private const int HistoryFrames = 12;
    private const int MaxQueuedMessages = 200;

    private readonly IAudioCapture _capture;
    private readonly IAudioDeviceManager _devices;
    private readonly IAudioOutputs _outputs;
    private readonly IVoiceActivityDetector _detector;
    private readonly VolumeController _volume;
    private readonly IMediaPlayback? _media;
    private readonly SettingsService _settingsService;
    private readonly ILogger<ApplicationCoordinator> _logger;
    private readonly BlockingCollection<Action> _queue = [];
    private readonly EvoMuteStateMachine _machine = new();
    private readonly float[] _frame = new float[AudioFormat.FrameSamples];
    private readonly Thread _worker;

    private AppSettings _settings;
    private AudioDeviceInfo? _microphone;
    private StatusProblem _problem;
    private int _frameFill;
    private bool _capturing;
    private SuspendReason _suspendReasons;
    private readonly IRunningApplications? _running;
    private string? _suspendedBy;
    private string? _publishedSuspendedBy;
    private bool _publishedPaused;
    private bool _publishedRestorePending;
    private bool _publishedWaits;
    private long _nextSuspendCheck;
    private bool _inCall;
    private string? _browser;
    private string? _followed;
    private string? _refused; // a followed microphone that failed; left alone while that program records from it
    private long _browserGoneAt;
    private string? _publishedBrowser;
    private bool _browserCall;
    private bool _browserAsked;
    private long _browserAskedAt;
    private readonly SpeakerLoopGuard _loop = new();
    private List<float>? _calibration;
    private long _calibrationEnds;
    private TaskCompletionSource<int?>? _calibrated;
    private IReadOnlyCollection<MicrophoneUser> _users = [];
    private MuteReason _publishedReason;
    private bool _publishedInCall;
    private volatile bool _stopping;
    private int _disposed;
    private bool _voiced;
    private float _level;
    private float _probability;
    private long _lastSamples;
    private long _nextRetry;
    private long _testEnds;
    private long _lastAttempt;
    private long _nextSettle;
    private long _nextSummary;
    private long _lastForeignUse;
    private int _generation;
    private bool _callMode;
    private bool _callModeStuck;
    private long _lastCallMode;
    private long _lastMicrophoneUse;
    private bool _loggedInUse;
    private long _loggedInUseAt;
    private HeadsetProfile _loggedProfile;
    private int _failures;
    private long _heartbeat;
    private bool _receivedSamples;
    private volatile bool _keepListening;
    private readonly Queue<(float Probability, float Db)> _history = new();
    private MuteEvent? _currentMute;
    private long _currentMuteTimestamp;
    private int _samplesDropped;
    private int _settleBackoffSeconds = 1;
    private bool _restoringAfterSpeech;
    private IReadOnlyList<MuteEvent> _recentMutes = [];
    private int _summaryFrames;
    private int _summaryIgnored;
    private float _summaryMaxProbability;
    private float _summaryMaxDb = -120;
    private EvoMuteState _publishedState = EvoMuteState.Disabled;
    private StatusProblem _publishedProblem;
    private volatile CoordinatorStatus _status = new(
        EvoMuteState.Disabled, MuteReason.Speech, StatusProblem.None, null, 0, 0, false, MuteMode.CompleteSilence, MuteTrigger.Speech, []);

    public ApplicationCoordinator(
        IAudioCapture capture,
        IAudioDeviceManager devices,
        IAudioOutputs outputs,
        IVoiceActivityDetector detector,
        VolumeController volume,
        SettingsService settings,
        ILogger<ApplicationCoordinator> logger,
        IRunningApplications? running = null,
        IMediaPlayback? media = null)
    {
        _media = media;
        _running = running;
        _capture = capture;
        _devices = devices;
        _outputs = outputs;
        _detector = detector;
        _volume = volume;
        _settingsService = settings;
        _settings = settings.Current;
        _logger = logger;
        _worker = new Thread(Run) { IsBackground = true, Name = "EvoMute worker", Priority = ThreadPriority.AboveNormal };
    }

    private readonly ProfileSelector _profiles = new();

    /// <summary>
    /// Automation wants another profile active. Raised on the worker thread, repeatedly until the settings say so; the
    /// subscriber applies it on the thread that writes settings.
    /// </summary>
    public event Action<string>? ProfileRequested;

    /// <summary>The clock; tests move it forward instead of waiting.</summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Completes when the worker has done everything that was posted before this call.</summary>
    internal Task Drain()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(done.SetResult);
        return done.Task;
    }

    /// <summary>State or problem changed. Raised on the worker thread.</summary>
    public event Action<CoordinatorStatus>? StateChanged;

    /// <summary>
    /// The sound was muted while this browser records; the user may answer with <see cref="TreatBrowserAsCall"/>.
    /// Raised on the worker thread.
    /// </summary>
    public event Action<string>? BrowserCallSuspected;

    /// <summary>What records in the browser now is a call: no muting until that browser stops recording.</summary>
    public void TreatBrowserAsCall() => Post(() =>
    {
        if (_browser is null)
        {
            return;
        }

        _logger.LogInformation("The recording in {Browser} is a call, says the user", _browser);
        _browserCall = true;
        UpdateUsers();
        UpdateStandby();
        UpdateCallMode();
    });

    /// <summary>Listens to the user's speech for a while and says which minimum level fits it.</summary>
    /// <returns>The level in dB, or null without a microphone or without enough speech.</returns>
    public Task<int?> CalibrateAsync(TimeSpan duration)
    {
        var done = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            _calibrated?.TrySetResult(null);
            _calibrated = done;
            _calibration = [];
            _calibrationEnds = After(duration);
        }))
        {
            done.TrySetResult(null);
        }

        return done.Task;
    }

    /// <summary>Listen even if no other application does, so that the microphone can be tried out in the settings.</summary>
    public bool KeepListening
    {
        get => _keepListening;
        set
        {
            _keepListening = value;
            Post(UpdateStandby);
        }
    }

    /// <summary>A browser that lets go of the microphone for a moment, e.g. to change it, is still in the same call.</summary>
    private static readonly TimeSpan BrowserGap = TimeSpan.FromSeconds(30);

    private bool MayListen => !_inCall && (!_settings.OnlyWhenMicrophoneInUse || _keepListening || _users.Count > 0);

    private bool IsSuspended => _suspendReasons != SuspendReason.None;

    /// <summary>
    /// Rounds of the worker thread. It stands still while that thread is stuck in a call that does not return.
    /// </summary>
    public long Heartbeat => Interlocked.Read(ref _heartbeat);

    /// <summary>Shut down properly: no more rounds are to be expected.</summary>
    public bool HasStopped => Volatile.Read(ref _disposed) != 0 && !_worker.IsAlive;

    /// <summary>Told to stop, but its thread is still in a call that does not return.</summary>
    public bool IsStuck => Volatile.Read(ref _disposed) != 0 && _worker.IsAlive;

    /// <summary>Latest snapshot, including the live microphone level.</summary>
    public CoordinatorStatus Status => _status;

    public void Start()
    {
        _loggedInUseAt = Time.GetTimestamp();
        _capture.SamplesAvailable += OnSamples;
        _capture.Failed += OnCaptureFailed;
        _devices.DevicesChanged += OnDevicesChanged;
        _outputs.SessionCreated += OnSessionCreated;
        _settingsService.Changed += OnSettingsChanged;
        Post(() =>
        {
            try
            {
                _volume.AdoptsJournal = true;
                _volume.Recover();
                _media?.Resume();
                UpdateUsers();
                CheckRunningApplications();
            }
            finally
            {
                // Whatever failed above, a program that is switched on must not sit there with a machine that is off.
                if (_settings.Enabled && !IsSuspended)
                {
                    Execute(_machine.Enable());
                    UpdateCapture();
                }
            }
        });
        _worker.Start();
    }

    /// <summary>Does nothing while suspended: then no audio is changed, also not on command.</summary>
    public void MuteNow() => Post(() =>
    {
        if (IsSuspended)
        {
            return;
        }

        _testEnds = 0;
        Execute(_machine.Hold(MuteReason.Manual));
    });

    public void RestoreAudio() => Post(() =>
    {
        _testEnds = 0;
        Execute(_machine.Release());
        if (!_volume.IsActive && _machine.State != EvoMuteState.Restoring)
        {
            _volume.RestoreNow(); // retries anything still pending
            _media?.Resume();
        }
    });

    public void TestMute(TimeSpan duration) => Post(() =>
    {
        if (IsSuspended || _machine.Reason == MuteReason.Manual)
        {
            return; // suspended, or already muted by command; the test must not end that
        }

        Execute(_machine.Hold(MuteReason.Manual));
        _testEnds = Time.GetTimestamp() + (long)(duration.TotalSeconds * Time.TimestampFrequency);
    });

    /// <summary>Restores audio and releases the microphone before the computer sleeps.</summary>
    public void Suspend(SuspendReason reason)
    {
        var done = new ManualResetEventSlim(); // not disposed: the worker may signal it after the timeout
        if (!Post(() => SuspendNow(reason, done.Set)))
        {
            return;
        }

        done.Wait(TimeSpan.FromSeconds(2));
    }

    private void SuspendNow(SuspendReason reason, Action? restored = null)
    {
        _logger.LogInformation("Suspending: {Reason}", reason);
        _suspendReasons |= reason;
        _callMode = false;
        var command = _machine.Disable();
        _volume.RestoreNow(); // first: even if the microphone driver hangs, audio is already back
        StopCapture();
        restored?.Invoke();
        if (command == MuteCommand.RestoreNow)
        {
            EndEvent("interrupted");
            TryResumeMedia();
        }
    }

    /// <summary>
    /// Stops automatic muting and restores audio before an installation. <see cref="Resume"/> takes it back.
    /// </summary>
    /// <returns>
    /// True only when nothing is left that could be restored now (closed applications stay in the journal);
    /// false also when the worker does not answer in time.
    /// </returns>
    public async Task<bool> PrepareForUpdateAsync()
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Post(() =>
        {
            SuspendNow(SuspendReason.Update);
            done.SetResult(!_volume.BlocksInstallation);
        }))
        {
            return false;
        }

        try
        {
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>Ends one reason; work continues when none is left.</summary>
    public void Resume(SuspendReason reason) => Post(() => ResumeNow(reason));

    private void ResumeNow(SuspendReason reason)
    {
        if ((_suspendReasons & reason) == 0)
        {
            return;
        }

        _suspendReasons &= ~reason;
        _logger.LogInformation("Resuming after {Reason}; remaining: {Remaining}", reason, _suspendReasons);
        if (_settings.Enabled && !IsSuspended)
        {
            UpdateUsers();
            Execute(_machine.Enable());
            UpdateCapture();
        }
    }

    /// <summary>Suspends while an application with a suspend rule runs, and asks for the profile of running ones.</summary>
    private void CheckRunningApplications()
    {
        var suspends = _settings.Rules.Any(r => r is { Enabled: true, Policy: RulePolicy.Suspend });
        var names = _running is not null && (suspends || _settings.Profiles.Any(p => p.Applications.Count > 0))
            ? _running.GetNames()
            : [];
        if ((_suspendReasons & (SuspendReason.Sleep | SuspendReason.SessionEnding | SuspendReason.Update)) == 0
            && _profiles.Next(_settings, names) is { } profile)
        {
            try
            {
                ProfileRequested?.Invoke(profile);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Profile switch subscriber failed");
            }
        }

        var found = !suspends ? null : names
            .Where(n => ApplicationRules.Find(_settings.Rules, n)?.Policy == RulePolicy.Suspend)
            .Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        _nextSuspendCheck = After(SuspendCheckInterval);
        if (found == _suspendedBy)
        {
            return;
        }

        var was = _suspendedBy;
        _suspendedBy = found;
        if (was is null)
        {
            SuspendNow(SuspendReason.Application);
        }
        else if (found is null)
        {
            ResumeNow(SuspendReason.Application);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _settingsService.Changed -= OnSettingsChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
        _outputs.SessionCreated -= OnSessionCreated;
        _stopping = true;
        try
        {
            _queue.Add(static () => { });
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            // Already completing/disposed.
        }

        try
        {
            _queue.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (_worker.IsAlive && !_worker.Join(TimeSpan.FromSeconds(5)))
        {
            _logger.LogError("The worker thread did not stop in time");
        }

        _capture.SamplesAvailable -= OnSamples;
        _capture.Failed -= OnCaptureFailed;
        if (!_worker.IsAlive)
        {
            _queue.Dispose();
        }
    }

    private void OnSamples(float[] samples)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        // After a stall old audio is worthless: drop it instead of reacting late.
        try
        {
            if (_queue.Count < MaxQueuedMessages)
            {
                var generation = Volatile.Read(ref _generation);
                Post(() =>
                {
                    if (generation == _generation)
                    {
                        ProcessSamples(samples);
                    }
                });
            }
            else
            {
                Interlocked.Exchange(ref _samplesDropped, 1);
            }
        }
        catch (ObjectDisposedException)
        {
            // Coordinator disposed concurrently with a late capture callback.
        }
    }

    private void OnCaptureFailed(Exception error)
    {
        var generation = Volatile.Read(ref _generation);
        Post(() =>
        {
            // A late failure of a replaced stream says nothing about the current one.
            if (_capturing && generation == _generation)
            {
                _logger.LogWarning(error, "Microphone stream ended");
                LoseMicrophone(StatusProblem.MicrophoneFailed);
            }
        });
    }

    private void OnDevicesChanged() => Post(() =>
    {
        _loop.Reset();
        _refused = null;
        _settleBackoffSeconds = 1;
        _nextSettle = 0;
        // Bluetooth headsets raise bursts of events. After a failure they must not become bursts of attempts.
        if (_failures == 0 || Time.GetElapsedTime(_lastAttempt) > TimeSpan.FromSeconds(1))
        {
            UpdateCapture();
        }
        else
        {
            _nextRetry = Math.Min(_nextRetry, _lastAttempt + Time.TimestampFrequency);
        }

        SettlePending();
        _volume.Refresh();
    });

    private void OnSessionCreated() => Post(() =>
    {
        _settleBackoffSeconds = 1;
        _nextSettle = 0;
        SettlePending();
        _volume.Refresh();
    });

    private void OnSettingsChanged(AppSettings settings) => Post(() => ApplySettings(settings));

    /// <returns>False while shutting down; late device notifications are irrelevant then.</returns>
    private bool Post(Action action)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return false;
        }

        try
        {
            _queue.Add(action);
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }

    private void Run()
    {
        var nextTick = Time.GetTimestamp();
        while (!_stopping)
        {
            Interlocked.Increment(ref _heartbeat);
            try
            {
                // While it waits for a dictation there is no audio that wakes this thread, so it looks more often.
                var idle = !_capturing && (!_settings.Enabled || IsSuspended);
                var tick = idle ? TimeSpan.FromSeconds(2) : _capturing ? TickInterval : FastTickInterval;
                var wait = _machine.State == EvoMuteState.Restoring ? FadeInterval : tick;
                if (_queue.TryTake(out var action, wait))
                {
                    action();
                }

                if (_machine.State == EvoMuteState.Restoring && _volume.StepRestore())
                {
                    if (_restoringAfterSpeech)
                    {
                        _restoringAfterSpeech = false;
                        _loop.Restored(Now);
                    }

                    Execute(_machine.RestoreCompleted());
                }

                if (Time.GetTimestamp() >= nextTick)
                {
                    nextTick = After(tick);
                    Tick();
                }

                Publish();
            }
            catch (Exception e)
            {
                HandleFault(e);
                try
                {
                    Publish();
                }
                catch (Exception publishError)
                {
                    _logger.LogError(publishError, "Status subscriber failed");
                }
            }
        }

        _calibrated?.TrySetResult(null);
        EndEvent("EvoMute closes");
        _volume.RestoreNow();
        TryResumeMedia();
        StopCapture();
    }

    private void TryResumeMedia()
    {
        try
        {
            _media?.Resume();
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Media playback could not be resumed");
        }
    }

    private void Tick()
    {
        var now = Time.GetTimestamp();
        if (_testEnds != 0 && now >= _testEnds)
        {
            _testEnds = 0;
            Execute(_machine.ReleaseHold(MuteReason.Manual));
        }

        if (now >= _nextSuspendCheck)
        {
            CheckRunningApplications();
        }

        UpdateUsers();
        _volume.Refresh();
        if (now >= _nextSettle)
        {
            SettlePending();
            _nextSettle = After(TimeSpan.FromSeconds(_settleBackoffSeconds));
        }

        if (now >= _nextSummary)
        {
            WriteSummary();
        }

        UpdateStandby();
        UpdateCallMode();
        FollowRecordingMicrophone();
        EndCalibration(now);
        if (_capturing && Time.GetElapsedTime(_lastSamples) > (_receivedSamples ? StallTimeout : FirstSampleTimeout))
        {
            _logger.LogWarning("The microphone delivers no data; reopening it");
            LoseMicrophone(StatusProblem.MicrophoneFailed);
        }

        if (!_capturing && _machine.State != EvoMuteState.Standby && now >= _nextRetry)
        {
            UpdateCapture();
        }
    }

    private void ProcessSamples(ReadOnlySpan<float> samples)
    {
        if (!_capturing)
        {
            return;
        }

        if (Interlocked.Exchange(ref _samplesDropped, 0) != 0)
        {
            _frameFill = 0;
            _detector.Reset();
        }

        _lastSamples = Time.GetTimestamp();
        _receivedSamples = true;
        _failures = 0;
        while (!samples.IsEmpty)
        {
            var count = Math.Min(samples.Length, _frame.Length - _frameFill);
            samples[..count].CopyTo(_frame.AsSpan(_frameFill));
            samples = samples[count..];
            _frameFill += count;
            if (_frameFill == _frame.Length)
            {
                _frameFill = 0;
                ProcessFrame();
            }
        }
    }

    private void ProcessFrame()
    {
        var sum = 0f;
        for (var i = 0; i < _frame.Length; i++)
        {
            var sample = _frame[i];
            if (!float.IsFinite(sample))
            {
                sample = 0f;
                _frame[i] = 0f;
            }

            sum += sample * sample;
        }

        _level = MathF.Sqrt(sum / _frame.Length);
        var probability = _detector.Process(_frame);
        _probability = float.IsFinite(probability) ? probability : 0f;
        var db = SpeechGate.ToDb(_level);
        _voiced = db >= _settings.MinimumLevelDb && SpeechGate.IsVoiced(_probability, _settings.VoiceSensitivity, _voiced);
        if (_probability >= SpeechGate.Threshold(_settings.VoiceSensitivity))
        {
            _calibration?.Add(db); // without the minimum level, which is what is being looked for
        }

        _voiced &= !_loop.IsPaused(Now);
        _history.Enqueue((_probability, db));
        if (_history.Count > HistoryFrames)
        {
            _history.Dequeue();
        }

        _summaryFrames++;
        _summaryMaxProbability = Math.Max(_summaryMaxProbability, _probability);
        _summaryMaxDb = Math.Max(_summaryMaxDb, db);
        var before = _machine.State;
        Execute(_machine.ProcessFrame(_voiced, AudioFormat.FrameMs, SpeechGate.Evidence(_probability, _settings.VoiceSensitivity)));
        if (before == EvoMuteState.SpeechDetected && _machine.State == EvoMuteState.Listening)
        {
            _summaryIgnored++;
        }
    }

    private void Execute(MuteCommand command)
    {
        switch (command)
        {
            case MuteCommand.Mute:
                _volume.Mute(MuteOptions.From(_settings));
                PauseMedia(); // after the mute, which must not wait for a player
                BeginEvent();
                AskAboutBrowser();
                WatchForSpeakerLoop();
                break;
            case MuteCommand.BeginRestore:
                var afterSpeech = _currentMute?.Reason == MuteReason.Speech;
                EndEvent(_inCall ? "a call started" : _callMode ? "restore command" : _settings.Trigger == MuteTrigger.HeadsetCallMode ? "headset back in music mode" : "silence or restore command");
                _volume.BeginRestore(_settings.RestoreFadeMs);
                _media?.Resume();
                if (afterSpeech)
                {
                    if (_machine.State == EvoMuteState.Restoring && _volume.HasPending)
                    {
                        _restoringAfterSpeech = true;
                        _loop.Restored(Now);
                    }
                    else
                    {
                        _restoringAfterSpeech = false;
                        _loop.Restored(Now);
                    }
                }

                break;
            case MuteCommand.RestoreNow:
                _restoringAfterSpeech = false;
                EndEvent("interrupted");
                _volume.RestoreNow();
                _media?.Resume();
                break;
        }
    }

    private TimeSpan Now => TimeSpan.FromSeconds((double)Time.GetTimestamp() / Time.TimestampFrequency);

    private void AskAboutBrowser()
    {
        if (_browser is null || _browserCall || _browserAsked || !_settings.AskAboutBrowserCalls
            || _machine.Reason is not (MuteReason.Speech or MuteReason.HeadsetCallMode)
            || (_browserAskedAt != 0 && Time.GetElapsedTime(_browserAskedAt) < BrowserQuestionPause))
        {
            return;
        }

        _browserAsked = true;
        _browserAskedAt = Time.GetTimestamp();
        try
        {
            BrowserCallSuspected?.Invoke(_browser);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Browser call prompt subscriber failed");
        }
    }

    // Only loudspeakers can feed the microphone, so headphones are never paused.
    private void WatchForSpeakerLoop()
    {
        if (_machine.Reason != MuteReason.Speech || _machine.IsHeld || !_loop.Muted(Now))
        {
            return;
        }

        var chosen = _settings.OutputDeviceId;
        bool loudspeaker;
        try
        {
            loudspeaker = _devices.GetOutputs()
                .Any(o => o.IsLoudspeaker && (chosen == AppSettings.DefaultDevice ? o.IsDefault : o.Id == chosen));
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return;
        }

        if (!loudspeaker)
        {
            _loop.Reset();
            return;
        }

        _logger.LogWarning("The loudspeakers keep setting off the muting; no muting for speech for {Time}", SpeakerLoopGuard.Break);
        Execute(_machine.Release());
    }

    private void PauseMedia()
    {
        if (_settings.PauseMedia)
        {
            var firefoxRule = ApplicationRules.Find(_settings.Rules, "firefox");
            var skipFirefoxHash = firefoxRule?.Policy is RulePolicy.Exclude or RulePolicy.Suspend;
            // The same applications the mute applies to; avoid pausing Firefox when it reports a hash AUMID.
            _media?.Pause(name =>
                !(skipFirefoxHash && MediaApplications.IsOpaqueHash(name))
                && ApplicationRules.Change(_settings.Rules, name, _settings.MuteMode, _settings.MutedVolumePercent) is not null);
        }
    }

    private void BeginEvent()
    {
        if (_currentMute is not null)
        {
            EndEvent("restarted");
        }

        var strongest = _history.Count > 0 ? _history.MaxBy(h => h.Probability) : default;
        _currentMuteTimestamp = Time.GetTimestamp();
        _currentMute = new MuteEvent(
            Time.GetLocalNow(), _machine.Reason, strongest.Probability, strongest.Db, _microphone?.Name ?? "");
        if (_machine.IsHeld)
        {
            _logger.LogInformation("MUTE by {Reason}, mode {Mode}, output present {Output}", _machine.Reason, _settings.MuteMode, _volume.HasTarget);
        }
        else
        {
            _logger.LogInformation(
                "MUTE by speech, mode {Mode}, output present {Output}, threshold {Threshold:F2}, minimum {Minimum} dB, last frames (probability/dB): {Frames}",
                _settings.MuteMode, _volume.HasTarget, SpeechGate.Threshold(_settings.VoiceSensitivity), _settings.MinimumLevelDb,
                string.Join(' ', _history.Select(h => FormattableString.Invariant($"{h.Probability:F2}/{h.Db:F0}"))));
        }

        PublishEvents(_currentMute);
    }

    private void EndEvent(string reason)
    {
        if (_currentMute is not { } mute)
        {
            return;
        }

        _currentMute = null;
        var finished = mute with { Duration = Time.GetElapsedTime(_currentMuteTimestamp) };
        _logger.LogInformation("RESTORE after {Seconds:F1} s: {Reason}", finished.Duration.Value.TotalSeconds, reason);
        _recentMutes = [.. _recentMutes.Skip(1)];
        PublishEvents(finished);
    }

    private void PublishEvents(MuteEvent latest) => _recentMutes = [latest, .. _recentMutes.Take(MaxRecentMutes - 1)];

    /// <summary>Shows in the log what the microphone was like while nothing was muted.</summary>
    private void WriteSummary()
    {
        _nextSummary = After(SummaryInterval);
        if (_summaryFrames > 0)
        {
            _logger.LogInformation(
                "Summary: state {State}, {Seconds:F0} s analysed, highest probability {Probability:F2}, loudest {Db:F0} dB, {Ignored} short sound(s) ignored",
                _machine.State, _summaryFrames * AudioFormat.FrameMs / 1000, _summaryMaxProbability, _summaryMaxDb, _summaryIgnored);
        }

        (_summaryFrames, _summaryIgnored, _summaryMaxProbability, _summaryMaxDb) = (0, 0, 0, -120);
    }

    private long After(TimeSpan delay) => Time.GetTimestamp() + (long)(delay.TotalSeconds * Time.TimestampFrequency);

    /// <summary>After this time in call mode the user is told why there is no sound.</summary>
    public TimeSpan LongMuteTime { get; init; } = TimeSpan.FromMinutes(10);

    public TimeSpan SuspendCheckInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How long to wait for music mode after the microphone was released. Some headsets get stuck.</summary>
    public TimeSpan CallModeTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Mutes while a headset is in call mode, without opening the microphone itself.</summary>
    private void UpdateCallMode()
    {
        if (_settings.Trigger != MuteTrigger.HeadsetCallMode || !_settings.Enabled || IsSuspended)
        {
            return;
        }

        if (_inCall)
        {
            // Not a dictation: the other person must stay audible.
            _callMode = false;
            Execute(_machine.ReleaseHold(MuteReason.HeadsetCallMode));
            return;
        }

        var inUse = _users.Any(u => u.IsBluetooth);
        var profile = _devices.GetHeadsetProfile();
        LogHeadset(inUse, profile);
        if (profile != HeadsetProfile.Call)
        {
            _callModeStuck = false;
        }

        if (inUse || (profile == HeadsetProfile.Call && !_callModeStuck))
        {
            var now = Time.GetTimestamp();
            if (inUse || !_callMode)
            {
                _lastMicrophoneUse = now;
            }

            _lastCallMode = now;
            if (!_callMode)
            {
                // Only the change mutes, so that "Restore audio" lasts until the next call or dictation.
                _callMode = true;
                Execute(_machine.Hold(MuteReason.HeadsetCallMode));
            }

            if (!inUse && Time.GetElapsedTime(_lastMicrophoneUse) > CallModeTimeout)
            {
                _callModeStuck = true;
                _logger.LogWarning("The headset stays in call mode although no microphone is in use; restoring audio");
            }

            return;
        }

        if (!_callMode
            || Time.GetElapsedTime(_lastCallMode) < ProfileSettleTime
            || Time.GetElapsedTime(_lastMicrophoneUse).TotalMilliseconds < _settings.SpeechReleaseMs)
        {
            return;
        }

        _callMode = false;
        Execute(_machine.ReleaseHold(MuteReason.HeadsetCallMode));
    }

    /// <summary>Every change with its delay, so that a log shows how a headset switches.</summary>
    private void LogHeadset(bool inUse, HeadsetProfile profile)
    {
        if (inUse != _loggedInUse)
        {
            _loggedInUse = inUse;
            _loggedInUseAt = Time.GetTimestamp();
            _logger.LogInformation(
                "Headset microphone {Change}, profile {Profile}, recording: [{Users}]",
                inUse ? "OPENED" : "RELEASED", profile, string.Join(", ", _users.Select(u => u.Application)));
        }

        if (profile != _loggedProfile)
        {
            _logger.LogInformation(
                "Headset profile {From} -> {To}, {Seconds:F1} s after the microphone was {Change}",
                _loggedProfile, profile, Time.GetElapsedTime(_loggedInUseAt).TotalSeconds, inUse ? "opened" : "released");
            _loggedProfile = profile;
        }
    }

    private void UpdateUsers()
    {
        _users = _devices.GetMicrophoneUsers();
        _browser = _settings.PauseDuringCalls
            ? _users.Select(u => u.Application)
                .FirstOrDefault(a => KnownApplications.Browsers.Contains(a, StringComparer.OrdinalIgnoreCase))
            : null;
        if (_browser is not null)
        {
            _browserGoneAt = 0;
        }
        else if (_browserCall || _browserAsked)
        {
            if (_browserGoneAt == 0)
            {
                _browserGoneAt = Time.GetTimestamp();
            }
            else if (Time.GetElapsedTime(_browserGoneAt) > BrowserGap)
            {
                _browserCall = false; // the next recording is asked about anew
                _browserAsked = false;
                _browserGoneAt = 0;
            }
        }

        if (_refused is not null && !_users.Any(u => u.DeviceId == _refused))
        {
            _refused = null;
        }

        var inCall = _browserCall || (_settings.PauseDuringCalls
            && _users.Any(u => _settings.CallApplications.Contains(u.Application, StringComparer.OrdinalIgnoreCase)));
        if (inCall != _inCall)
        {
            _inCall = inCall;
            _logger.LogInformation("Call {Change}, recording: [{Users}]", inCall ? "STARTED, not muting" : "ENDED", string.Join(", ", _users.Select(u => u.Application)));
        }
    }

    /// <summary>Opens and closes the microphone together with other applications, if the user wants that.</summary>
    private void UpdateStandby()
    {
        if (!_settings.Enabled || IsSuspended || _settings.Trigger != MuteTrigger.Speech)
        {
            return;
        }

        if (MayListen)
        {
            _lastForeignUse = Time.GetTimestamp();
            if (_machine.State == EvoMuteState.Standby)
            {
                _logger.LogInformation("Listening is needed (settings open: {Settings})", _keepListening);
                Execute(_machine.LeaveStandby());
                UpdateCapture();
            }
        }
        else if (_machine.State != EvoMuteState.Standby && !_machine.IsHeld
            && (_inCall || Time.GetElapsedTime(_lastForeignUse) > StandbyDelay))
        {
            _logger.LogInformation("Standing by (call: {Call})", _inCall);
            Execute(_machine.EnterStandby());
            StopCapture();
            _problem = StatusProblem.None;
        }
    }

    private void EndCalibration(long now)
    {
        if (_calibration is { } levels && now >= _calibrationEnds)
        {
            _calibration = null;
            _calibrated?.TrySetResult(LevelCalibration.Suggest(levels));
            _calibrated = null;
        }
    }

    /// <summary>
    /// With "the Windows default", listens where the recording program records: the default may be another microphone,
    /// and opening a Bluetooth one would put the headset into call mode for nothing.
    /// </summary>
    private string WantedMicrophone()
    {
        var chosen = _settings.MicrophoneDeviceId;
        if (chosen != AppSettings.DefaultDevice)
        {
            return chosen;
        }

        var used = _users.Where(u => u.DeviceId.Length > 0 && u.DeviceId != _refused)
            .OrderBy(u => u.IsBluetooth).Select(u => u.DeviceId).ToList();
        if (used.Count == 0)
        {
            // Nobody records: stay where we followed a program to, rather than open another microphone for the last
            // moments before the program stands by. Listening all the time goes back, or a headset stays in call mode.
            if (_users.Count == 0 && _capturing && _settings.OnlyWhenMicrophoneInUse && !_keepListening
                && _followed is not null && _microphone?.Id == _followed)
            {
                return _followed;
            }

            _followed = null;
            return chosen;
        }

        var standard = _devices.ResolveMicrophone(chosen)?.Id;
        // Stay on the open microphone while a program records from it, whatever else starts to record.
        var wanted = _capturing && _microphone is { } open && used.Contains(open.Id) ? open.Id
            : standard is not null && used.Contains(standard) ? standard
            : used[0];
        _followed = wanted == standard ? null : wanted;
        return _followed ?? chosen;
    }

    private void FollowRecordingMicrophone()
    {
        // Not in the middle of a mute: changing the microphone gives the sound back.
        if (_capturing && _settings.MicrophoneDeviceId == AppSettings.DefaultDevice && (_users.Count > 0 || _followed is not null)
            && _machine.State == EvoMuteState.Listening)
        {
            UpdateCapture();
        }
    }

    private void ApplySettings(AppSettings settings)
    {
        var previous = _settings;
        _settings = settings;
        if (settings.OutputDeviceId != previous.OutputDeviceId || settings.Trigger != previous.Trigger)
        {
            _loop.Reset();
        }
        _machine.ActivationMs = settings.SpeechActivationMs;
        _machine.ReleaseMs = settings.SpeechReleaseMs;
        if (!previous.Rules.SequenceEqual(settings.Rules))
        {
            CheckRunningApplications();
        }

        if (previous.PauseMedia && !settings.PauseMedia)
        {
            _media?.Resume();
        }

        if (!settings.Enabled && previous.Enabled)
        {
            _callMode = false;
            Execute(_machine.Disable());
            StopCapture();
            UpdateCapture();
            return;
        }

        if (settings.Trigger != previous.Trigger)
        {
            _callMode = false;
            Execute(_machine.ReleaseHold(MuteReason.HeadsetCallMode));
        }

        if (settings.Enabled && !IsSuspended && _volume.IsActive && !Equivalent(MuteOptions.From(previous), MuteOptions.From(settings)))
        {
            _volume.RestoreNow();
            _volume.Mute(MuteOptions.From(settings));
        }

        if (settings.Enabled && !previous.Enabled && !IsSuspended)
        {
            Execute(_machine.Enable());
        }

        UpdateCapture();
    }

    private static bool Equivalent(MuteOptions a, MuteOptions b) =>
        a with { Rules = b.Rules } == b && a.Rules.SequenceEqual(b.Rules);

    /// <summary>Makes the open microphone match the settings and the devices present.</summary>
    private void UpdateCapture()
    {
        _machine.ActivationMs = _settings.SpeechActivationMs;
        _machine.ReleaseMs = _settings.SpeechReleaseMs;
        if (!_settings.Enabled || IsSuspended)
        {
            StopCapture();
            return;
        }

        if (_settings.Trigger == MuteTrigger.HeadsetCallMode)
        {
            // Opening the microphone here would itself force the headset into call mode.
            if (_capturing)
            {
                Execute(_machine.DeviceLost());
                StopCapture();
            }

            if (!_machine.IsHeld && _machine.State != EvoMuteState.Restoring)
            {
                Execute(_machine.EnterStandby());
            }

            _problem = StatusProblem.None;
            return;
        }

        if (!_capturing && !MayListen)
        {
            Execute(_machine.EnterStandby());
            _problem = StatusProblem.None;
            return;
        }

        _lastAttempt = Time.GetTimestamp();

        var wanted = _devices.ResolveMicrophone(WantedMicrophone());
        if (_capturing && wanted?.Id == _microphone?.Id)
        {
            return;
        }

        if (wanted is null)
        {
            LoseMicrophone(StatusProblem.NoMicrophone);
            return;
        }

        if (_capturing)
        {
            Execute(_machine.DeviceLost()); // never carry a mute over to another microphone
        }

        StopCapture();
        Interlocked.Increment(ref _generation);
        try
        {
            _capture.Start(wanted.Id);
        }
        catch (AudioDeviceException e)
        {
            if (_problem == StatusProblem.None)
            {
                _logger.LogWarning(e, "Microphone could not be opened");
            }

            LoseMicrophone(e.AccessDenied ? StatusProblem.MicrophoneAccessDenied : StatusProblem.MicrophoneFailed);
            return;
        }

        _detector.Reset();
        _frameFill = 0;
        _voiced = false;
        _capturing = true;
        _receivedSamples = false;
        _lastForeignUse = Time.GetTimestamp();
        _lastSamples = Time.GetTimestamp();
        _microphone = wanted;
        _problem = StatusProblem.None;
        _logger.LogInformation("Listening on {Microphone} (Bluetooth {Bluetooth})", wanted.Name, wanted.IsBluetooth);
        Execute(_machine.DeviceReady());
    }

    private void LoseMicrophone(StatusProblem problem)
    {
        if (_followed is not null)
        {
            _refused = _followed; // e.g. held by the recording program alone; the Windows default may still do
            _followed = null;
        }

        Execute(_machine.DeviceLost());
        StopCapture();
        if (_problem != problem)
        {
            _logger.LogWarning("Microphone unavailable: {Problem}", problem);
        }

        _problem = problem;
        ScheduleRetry();
    }

    private void ScheduleRetry()
    {
        _nextRetry = After(TimeSpan.FromSeconds(RetrySeconds[Math.Min(_failures, RetrySeconds.Length - 1)]));
        _failures++;
    }

    private void StopCapture()
    {
        _capturing = false;
        _capture.Stop();
        Interlocked.Increment(ref _generation); // messages of the old stream still in the queue are now void
        Array.Clear(_frame);
        _frameFill = 0;
        _detector.Reset();
        _microphone = null;
        _level = 0;
        _probability = 0;
        _voiced = false;
    }

    /// <summary>A returning device or application may still carry a mute we could not undo.</summary>
    private void SettlePending()
    {
        if (!_volume.IsActive && _machine.State != EvoMuteState.Restoring)
        {
            if (_volume.HasPending)
            {
                _volume.RestoreNow();
                _waitsForApplication = _volume.HasPending && !_volume.BlocksInstallation;
                _settleBackoffSeconds = _volume.HasPending ? Math.Min(_settleBackoffSeconds * 2, 15) : 1;
            }
            else
            {
                _waitsForApplication = false;
                _settleBackoffSeconds = 1;
            }

            TryResumeMedia();
        }
        else if (!_volume.HasPending)
        {
            _waitsForApplication = false;
            _settleBackoffSeconds = 1;
        }
    }

    /// <summary>All that is left to restore belongs to applications that are closed; read here because asking Windows is slow.</summary>
    private bool _waitsForApplication;

    private void HandleFault(Exception error)
    {
        _logger.LogError(error, "Processing failed; audio is being restored");
        _problem = StatusProblem.InternalError;
        _testEnds = 0;
        _callMode = false;
        try
        {
            Execute(_machine.Fault());
            _volume.RestoreNow();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Audio could not be restored; the journal is kept for a later attempt");
        }

        try
        {
            StopCapture();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "The microphone could not be closed");
        }

        ScheduleRetry();
    }

    private void Publish()
    {
        var problem = _problem != StatusProblem.None ? _problem
            : _loop.IsPaused(Now) ? StatusProblem.SpeakerLoop
            : _volume.IsActive && !_volume.HasTarget ? StatusProblem.NoOutput
            : _machine.Reason == MuteReason.HeadsetCallMode && _currentMute is not null && Time.GetElapsedTime(_currentMuteTimestamp) > LongMuteTime ? StatusProblem.LongMute
            : StatusProblem.None;
        _status = new CoordinatorStatus(
            _machine.State, _machine.Reason, problem, _microphone, _level, _probability, _voiced, _settings.MuteMode, _settings.Trigger, _recentMutes, _inCall,
            _settings.Enabled ? _suspendedBy : null,
            _settings.Enabled && (_suspendReasons & SuspendReason.User) != 0,
            _volume.ChangedApplications,
            !_volume.IsActive && _machine.State != EvoMuteState.Restoring && _volume.HasPending,
            _inCall ? null : _browser)
        {
            WaitsForApplication = _waitsForApplication && !_volume.IsActive && _volume.HasPending,
        };
        if (_machine.State == _publishedState && problem == _publishedProblem
            && _machine.Reason == _publishedReason && _inCall == _publishedInCall && _status.SuspendedBy == _publishedSuspendedBy
            && _status.Paused == _publishedPaused
            && _status.RestorePending == _publishedRestorePending
            && _status.WaitsForApplication == _publishedWaits
            && _status.Browser == _publishedBrowser)
        {
            return;
        }

        _logger.LogDebug("State {From} -> {To}", _publishedState, _machine.State);
        _publishedState = _machine.State;
        _publishedProblem = problem;
        _publishedReason = _machine.Reason;
        _publishedInCall = _inCall;
        _publishedSuspendedBy = _status.SuspendedBy;
        _publishedPaused = _status.Paused;
        _publishedRestorePending = _status.RestorePending;
        _publishedWaits = _status.WaitsForApplication;
        _publishedBrowser = _status.Browser;
        try
        {
            StateChanged?.Invoke(_status);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "State subscriber failed");
        }
    }
}
