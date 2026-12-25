using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Updates;
using EvoMute.Updates.VelopackAdapter;
using Velopack.Locators;

namespace EvoMute.UnitTests;

public sealed class SafetyAuditTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute-audit-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private string JournalPath => Path.Combine(_directory, "recovery.json");

    // --- State machine exhaustive & property-based fuzzer -------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void State_machine_rejects_speech_in_hold_and_release_hold(bool hold)
    {
        var sm = new EvoMuteStateMachine();
        Assert.Throws<ArgumentOutOfRangeException>(() => hold ? sm.Hold(MuteReason.Speech) : sm.ReleaseHold(MuteReason.Speech));
    }

    [Fact]
    public void State_machine_hold_clears_wait_for_silence()
    {
        var sm = new EvoMuteStateMachine { ActivationMs = 32, ReleaseMs = 500 };
        sm.Enable();
        sm.DeviceReady();
        Assert.Equal(MuteCommand.Mute, sm.ProcessFrame(true, 32));
        Assert.Equal(MuteCommand.BeginRestore, sm.Release());
        Assert.Equal(MuteCommand.None, sm.RestoreCompleted());
        Assert.Equal(MuteCommand.None, sm.ProcessFrame(true, 32)); // waiting for silence

        Assert.Equal(MuteCommand.Mute, sm.Hold(MuteReason.Manual));
        Assert.Equal(MuteCommand.BeginRestore, sm.ReleaseHold(MuteReason.Manual));
        Assert.Equal(MuteCommand.None, sm.RestoreCompleted());
        Assert.Equal(MuteCommand.Mute, sm.ProcessFrame(true, 32)); // no stale wait-for-silence
    }

    [Fact]
    public void State_machine_fuzzer_preserves_safety_invariants()
    {
        var rng = new Random(20261225);
        var sm = new EvoMuteStateMachine();
        for (var i = 0; i < 15_000; i++)
        {
            var wasHolding = sm.State is EvoMuteState.Muted or EvoMuteState.ReleasePending or EvoMuteState.Restoring;
            var op = rng.Next(11);
            switch (op)
            {
                case 0:
                    sm.Enable();
                    break;
                case 1:
                    var disableCmd = sm.Disable();
                    Assert.Equal(wasHolding ? MuteCommand.RestoreNow : MuteCommand.None, disableCmd);
                    Assert.Equal(EvoMuteState.Disabled, sm.State);
                    Assert.False(sm.IsHeld);
                    break;
                case 2:
                    sm.DeviceReady();
                    break;
                case 3:
                    sm.DeviceLost();
                    break;
                case 4:
                    sm.EnterStandby();
                    break;
                case 5:
                    sm.LeaveStandby();
                    break;
                case 6:
                    var faultCmd = sm.Fault();
                    Assert.Equal(wasHolding ? MuteCommand.RestoreNow : MuteCommand.None, faultCmd);
                    Assert.True(sm.State is EvoMuteState.Error or EvoMuteState.Disabled);
                    Assert.False(sm.IsHeld);
                    break;
                case 7:
                    sm.Hold(rng.Next(2) == 0 ? MuteReason.Manual : MuteReason.HeadsetCallMode);
                    Assert.True(sm.IsHeld);
                    Assert.Equal(EvoMuteState.Muted, sm.State);
                    break;
                case 8:
                    sm.ReleaseHold(rng.Next(2) == 0 ? MuteReason.Manual : MuteReason.HeadsetCallMode);
                    break;
                case 9:
                    var rel = sm.Release();
                    if (rel == MuteCommand.BeginRestore)
                    {
                        Assert.False(sm.IsHeld);
                        Assert.Equal(EvoMuteState.Restoring, sm.State);
                    }
                    break;
                case 10:
                    if (rng.Next(2) == 0)
                    {
                        sm.RestoreCompleted();
                    }
                    else
                    {
                        sm.ProcessFrame(rng.Next(2) == 0, rng.Next(1, 100), rng.NextDouble());
                    }
                    break;
            }

            Assert.Equal(sm.Reason != MuteReason.Speech, sm.IsHeld);
        }
    }

    // --- VolumeController property-based safety fuzzer ----------------------

    [Fact]
    public void Volume_controller_fuzzer_never_leaves_owned_audio_muted_or_ducked()
    {
        var rng = new Random(20261225);
        var outputs = new FakeOutputs();
        var epA = outputs.Add("epA", 0.70f);
        var epB = outputs.Add("epB", 0.60f);
        var userMutedApp = epB.AddSession("teams");
        userMutedApp.Muted = true;
        var spotify = epA.AddSession("spotify");
        var chrome = epA.AddSession("chrome");
        var journal = new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance);
        var time = new ManualTime();
        var ctrl = new VolumeController(outputs, journal, NullLogger<VolumeController>.Instance) { Time = time };

        MuteOptions[] modes =
        [
            new(AppSettings.DefaultDevice, MuteMode.CompleteSilence, 0, []),
            new(AppSettings.DefaultDevice, MuteMode.AudioDucking, 20, []),
            new(AppSettings.DefaultDevice, MuteMode.ApplicationMuting, 0, [new() { Application = "teams", Policy = RulePolicy.Exclude }]),
        ];

        for (var i = 0; i < 3_000; i++)
        {
            var action = rng.Next(10);
            try
            {
                switch (action)
                {
                    case 0:
                        ctrl.Mute(modes[rng.Next(modes.Length)]);
                        break;
                    case 1:
                        ctrl.Refresh();
                        break;
                    case 2:
                        ctrl.BeginRestore(rng.Next(0, 300));
                        break;
                    case 3:
                        time.Skip(TimeSpan.FromMilliseconds(rng.Next(10, 200)));
                        ctrl.StepRestore();
                        break;
                    case 4:
                        ctrl.RestoreNow();
                        break;
                    case 5:
                        epB.Connected = rng.Next(4) != 0;
                        break;
                    case 6:
                        epA.BeforeMute = rng.Next(5) == 0 ? () => throw new COMException("transient") : null;
                        break;
                    case 7:
                        ctrl = new VolumeController(outputs, journal, NullLogger<VolumeController>.Instance) { Time = time };
                        ctrl.Recover();
                        break;
                    case 8:
                        epA.BeforeMute = null;
                        epB.Connected = true;
                        break;
                    case 9:
                        // Ensure user-owned mute on teams stays untouched.
                        Assert.True(userMutedApp.Muted);
                        break;
                }
            }
            catch (Exception e) when (e is COMException or IOException)
            {
                // Transient fault injected.
            }
        }

        epA.BeforeMute = null;
        epA.BeforeVolume = null;
        epB.BeforeMute = null;
        epB.BeforeVolume = null;
        epA.Connected = true;
        epB.Connected = true;
        ctrl.RestoreNow();

        Assert.False(epA.Muted);
        Assert.False(epB.Muted);
        Assert.False(spotify.Muted);
        Assert.False(chrome.Muted);
        Assert.Equal(0.70f, epA.Volume, 0.04f);
        Assert.Equal(0.60f, epB.Volume, 0.04f);
        Assert.True(userMutedApp.Muted);
        Assert.False(File.Exists(JournalPath));
    }

    // --- Regression tests for Wave 1 & Wave 2 fixes -------------------------

    [Fact]
    public void Cross_device_session_ownership_never_overrides_manual_mute_or_volume()
    {
        var outputs = new FakeOutputs();
        var epA = outputs.Add("epA", 0.8f);
        var epB = outputs.Add("epB", 0.8f);
        var chromeA = epA.AddSession("chrome");
        chromeA.Volume = 1.0f;
        var chromeB = epB.AddSession("chrome");
        chromeB.Muted = true;
        var journal = new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance);
        var ctrl = new VolumeController(outputs, journal, NullLogger<VolumeController>.Instance);

        ctrl.Mute(new MuteOptions(AppSettings.DefaultDevice, MuteMode.ApplicationMuting, 0, []));
        // A second manually-muted session added on Device B while _extending == true must NOT be treated as inherited from Device A.
        var chromeBLate = epB.AddSession("chrome");
        chromeBLate.Muted = true;
        ctrl.Refresh();
        ctrl.RestoreNow();
        Assert.False(chromeA.Muted);
        Assert.True(chromeB.Muted); // user's manual mute on device B must stay
        Assert.True(chromeBLate.Muted); // late user-muted session on device B must stay too

        chromeB.Muted = false;
        chromeB.Volume = 0.2f; // user's intentional low level on device B
        ctrl.Mute(new MuteOptions(AppSettings.DefaultDevice, MuteMode.AudioDucking, 20, []));
        ctrl.Refresh();
        ctrl.RestoreNow();
        Assert.Equal(1.0f, chromeA.Volume, 0.02f);
        Assert.Equal(0.2f, chromeB.Volume, 0.02f); // must NOT be blasted to 100%
    }

    [Fact]
    public void Coarse_non_bluetooth_volume_rounding_still_restores()
    {
        var outputs = new RoundingOutputs(0.56f, 0.24f);
        var journal = new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance);
        var ctrl = new VolumeController(outputs, journal, NullLogger<VolumeController>.Instance);

        ctrl.Mute(new MuteOptions("dac", MuteMode.AudioDucking, 20, []));
        Assert.Equal(0.24f, outputs.Endpoint.Volume, 0.001f); // rounded at write time (0.04 from 0.20)
        ctrl.RestoreNow();

        Assert.Equal(0.56f, outputs.Endpoint.Volume, 0.01f);
    }

    private sealed class RoundingOutputs(float initial, float roundedTarget) : IAudioOutputs
    {
        public RoundingEndpoint Endpoint { get; } = new(initial, roundedTarget);
        public event Action? SessionCreated { add { } remove { } }
        public IReadOnlyList<IAudioEndpoint> OpenTargets(string configuredId) => [Endpoint];
        public IAudioEndpoint? OpenEndpoint(string id) => id == "dac" ? Endpoint : null;
        public IReadOnlyList<IAudioSession> OpenSessions(string endpointId) => [];
    }

    private sealed class RoundingEndpoint(float initial, float roundedTarget) : IAudioEndpoint
    {
        private float _volume = initial;
        public string Id => "dac";
        public bool CanFade => true;
        public bool Muted { get; set; }
        public float Volume
        {
            get => _volume;
            set => _volume = Math.Abs(value - 0.20f) < 0.001f ? roundedTarget : value;
        }
        public void Dispose() { }
    }

    [Fact]
    public void Journal_write_failure_rolls_back_unapplied_entries_and_start_fades()
    {
        var outputs = new FakeOutputs();
        var ep = outputs.Add("ep", 0.5f);
        var journal = new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance);
        var ctrl = new VolumeController(outputs, journal, NullLogger<VolumeController>.Instance);

        Directory.CreateDirectory(JournalPath);
        Assert.ThrowsAny<Exception>(() => ctrl.Mute(new MuteOptions("ep", MuteMode.CompleteSilence, 0, [])));
        Assert.False(ctrl.HasPending);
        ep.Muted = true; // user's own mute
        ctrl.RestoreNow();
        Assert.True(ep.Muted); // untouched because no phantom entry remained

        Directory.Delete(JournalPath);
        ep.Muted = false;
        ctrl.Mute(new MuteOptions("ep", MuteMode.CompleteSilence, 0, []));
        File.Delete(JournalPath);
        Directory.CreateDirectory(JournalPath);
        Assert.ThrowsAny<Exception>(() => ctrl.BeginRestore(500));
        Directory.Delete(JournalPath);
        ctrl.RestoreNow();
        Assert.False(ep.Muted);
    }

    [Fact]
    public void Corrupt_journal_is_backed_up_and_expired_journal_is_deleted()
    {
        File.WriteAllText(JournalPath, "{ corrupt");
        var outputs = new FakeOutputs();
        var ctrl = new VolumeController(outputs, new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance), NullLogger<VolumeController>.Instance);
        ctrl.Recover();
        Assert.True(File.Exists(JournalPath + ".bad"));

        var expired = new JournalDocument(Environment.ProcessId,
        [
            new MuteEntry { DeviceId = "ep", AppliedMute = true, CreatedUtc = DateTimeOffset.UtcNow.AddDays(-60) },
        ]);
        File.WriteAllBytes(JournalPath, JsonSerializer.SerializeToUtf8Bytes(expired, CoreJsonContext.Default.JournalDocument));
        ctrl.Recover();
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void Coordinator_survives_throwing_subscriber_and_resumes_media_on_shutdown()
    {
        var settingsPath = Path.Combine(_directory, "settings.json");
        var settings = new SettingsService(settingsPath, NullLogger<SettingsService>.Instance);
        settings.Update(s => s with { OnlyWhenMicrophoneInUse = false, PauseMedia = true });
        var outputs = new FakeOutputs();
        var ep = outputs.Add("ep", 0.5f);
        var devices = new SimpleDevices();
        var capture = new SimpleCapture();
        var media = new CountingMedia();
        var journal = new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance);
        using var coordinator = new ApplicationCoordinator(
            capture, devices, outputs, new SimpleDetector(),
            new VolumeController(outputs, journal, NullLogger<VolumeController>.Instance),
            settings, NullLogger<ApplicationCoordinator>.Instance, media: media);
        coordinator.StateChanged += _ => throw new InvalidOperationException("broken subscriber");

        coordinator.Start();
        Assert.True(SpinWait.SpinUntil(() => coordinator.Status.State == EvoMuteState.Listening, TimeSpan.FromSeconds(5)));
        coordinator.MuteNow();
        Assert.True(SpinWait.SpinUntil(() => ep.Muted, TimeSpan.FromSeconds(5)));
        coordinator.Dispose();

        Assert.False(ep.Muted);
        Assert.True(media.Resumes >= 1);
    }

    [Fact]
    public void Concurrent_settings_updates_lose_zero_updates()
    {
        var path = Path.Combine(_directory, "concurrent-settings.json");
        var service = new SettingsService(path, NullLogger<SettingsService>.Instance);
        Parallel.For(0, 16, _ =>
        {
            for (var i = 0; i < 50; i++)
            {
                service.Update(s => s with { SpeechReleaseMs = Math.Clamp(s.SpeechReleaseMs + 1, 100, 10_000) });
            }
        });

        Assert.Equal(1200 + (16 * 50), service.Current.SpeechReleaseMs);
        Assert.NotNull(JsonSerializer.Deserialize(File.ReadAllBytes(path), CoreJsonContext.Default.AppSettings));
    }

    [Fact]
    public async Task Coordinator_concurrent_dispose_and_nan_samples_are_safe()
    {
        var settings = new SettingsService(Path.Combine(_directory, "nan-settings.json"), NullLogger<SettingsService>.Instance);
        settings.Update(s => s with { OnlyWhenMicrophoneInUse = false });
        var outputs = new FakeOutputs();
        var ep = outputs.Add("ep", 0.5f);
        var capture = new SimpleCapture();
        var coordinator = new ApplicationCoordinator(
            capture, new SimpleDevices(), outputs, new SimpleDetector(),
            new VolumeController(outputs, new RecoveryJournal(JournalPath, NullLogger<RecoveryJournal>.Instance), NullLogger<VolumeController>.Instance),
            settings, NullLogger<ApplicationCoordinator>.Instance);
        coordinator.Start();
        Assert.True(SpinWait.SpinUntil(() => coordinator.Status.State == EvoMuteState.Listening, TimeSpan.FromSeconds(5)));

        var nan = new float[AudioFormat.FrameSamples];
        nan[0] = float.NaN;
        nan[1] = float.PositiveInfinity;
        capture.Emit(nan);
        await coordinator.Drain().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(float.IsFinite(coordinator.Status.Level));
        Assert.True(float.IsFinite(coordinator.Status.SpeechProbability));

        Parallel.For(0, 8, _ => coordinator.Dispose());
        Assert.False(ep.Muted);
    }

    [Fact]
    public void Application_rules_wildcard_times_out_safely()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var matched = ApplicationRules.Matches("*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*a*b", new string('a', 40) + "c");
        sw.Stop();
        Assert.False(matched);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"ReDoS elapsed {sw.Elapsed}");
    }

    [Fact]
    public void Media_applications_detects_opaque_firefox_hash()
    {
        Assert.True(MediaApplications.IsOpaqueHash("308046B0AF4A39CB"));
        Assert.False(MediaApplications.IsOpaqueHash("firefox"));
        Assert.False(MediaApplications.IsOpaqueHash("Spotify"));
        Assert.False(MediaApplications.IsOpaqueHash("abc123"));
    }

    [Fact]
    public void App_paths_sanitizes_instance_name()
    {
        Assert.Equal("EvoMute", AppPaths.NameOfInstance(null));
        Assert.Equal("EvoMute", AppPaths.NameOfInstance("evomute"));
        Assert.Equal("EvoMuteTest", AppPaths.NameOfInstance(@"..\EvoMute/Test:1"[..^2]));
        Assert.Equal(64, AppPaths.NameOfInstance(new string('x', 100)).Length);
    }

    [Fact]
    public void Hotkey_rejects_comma_flag_bypass()
    {
        Assert.False(Hotkey.TryParse("Ctrl+Alt+A,B", out _));
        Assert.True(Hotkey.TryParse("Ctrl+Alt+M", out _));
    }

    [Fact]
    public void Hang_recovery_handles_future_last_timestamp()
    {
        var last = Path.Combine(_directory, "restart.last");
        File.WriteAllText(last, "");
        File.SetLastWriteTimeUtc(last, DateTime.UtcNow.AddHours(2));
        HangRecovery.RequestRestart(_directory, 99);
        Assert.True(HangRecovery.TakeRestartRequest(_directory, 99));
    }

    [Fact]
    public void Diagnostic_report_redacts_forward_slash_and_short_names()
    {
        var redacted = DiagnosticReport.Redact(@"C:/Users/Alice/foo and C:\Al\bar", "Al", "PC");
        Assert.DoesNotContain("Alice", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"\Al\", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<user>", redacted);
    }

    [Fact]
    public void Velopack_backend_rejects_insecure_repo_url_and_corrupt_rollback()
    {
        var rollback = Directory.CreateDirectory(Path.Combine(_directory, "rollback")).FullName;
        var packages = Directory.CreateDirectory(Path.Combine(_directory, "packages")).FullName;
        File.WriteAllText(Path.Combine(rollback, "broken.nupkg"), "not a zip");

        var locator = new TestVelopackLocator("EvoMuteTest", "3.0.0", packages);
        var insecure = new VelopackBackend(new UpdateLocations("http://evil.example/repo", null), rollback, locator);
        Assert.Null(insecure.PreviousVersion); // corrupt nupkg skipped cleanly

        var ex = Assert.Throws<UpdateException>(() =>
            insecure.CheckAsync(UpdateChannel.Stable, TestContext.Current.CancellationToken).GetAwaiter().GetResult());
        Assert.Equal(UpdateError.Untrusted, ex.Error);
    }

    [Fact]
    public void Release_signature_rejects_non_p256_keys()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var key = Convert.ToBase64String(p384.ExportSubjectPublicKeyInfo());
        var message = ReleaseSignature.Message("EvoMuteApp", "3.0.0", "AB", 10, "win-x64-stable");
        var notes = ReleaseSignature.Sign(p384, "notes", message);
        Assert.False(ReleaseSignature.Verify(key, notes, message));
    }

    [Fact]
    public void Rollback_package_tampering_is_detected()
    {
        var packages = Directory.CreateDirectory(Path.Combine(_directory, "packages")).FullName;
        var rollback = Directory.CreateDirectory(Path.Combine(_directory, "rollback")).FullName;
        var nupkg = Path.Combine(packages, "EvoMuteTest-2.0.0-full.nupkg");
        using (var zip = ZipFile.Open(nupkg, ZipArchiveMode.Create))
        {
            using var manifest = new StreamWriter(zip.CreateEntry("EvoMuteTest.nuspec").Open());
            manifest.Write("<package><metadata><id>EvoMuteTest</id><version>2.0.0</version></metadata></package>");
        }

        var v2 = new VelopackBackend(new UpdateLocations("", _directory), rollback, new TestVelopackLocator("EvoMuteTest", "2.0.0", packages));
        v2.KeepCurrentForRollback();

        var kept = Path.Combine(rollback, "EvoMuteTest-2.0.0-full.nupkg");
        File.Delete(kept);
        using (var zip = ZipFile.Open(kept, ZipArchiveMode.Create))
        {
            using var manifest = new StreamWriter(zip.CreateEntry("EvoMuteTest.nuspec").Open());
            manifest.Write("<package><metadata><id>EvoMuteTest</id><version>2.0.0</version></metadata></package>");
            manifest.Dispose();
            using var extra = new StreamWriter(zip.CreateEntry("tampered.txt").Open());
            extra.Write("modified");
        }

        var v3 = new VelopackBackend(new UpdateLocations("", _directory), rollback, new TestVelopackLocator("EvoMuteTest", "3.0.0", packages));
        Assert.Throws<InvalidDataException>(() => v3.RollBackAfterExit());
    }

    // --- Minimal local test doubles -----------------------------------------

    private sealed class SimpleCapture : IAudioCapture
    {
        public event Action<float[]>? SamplesAvailable;
        public event Action<Exception>? Failed { add { } remove { } }
        public void Start(string deviceId) { }
        public void Stop() { }
        public void Dispose() { }
        public void Emit(float[] samples) => SamplesAvailable?.Invoke(samples);
    }

    private sealed class SimpleDevices : IAudioDeviceManager
    {
        public event Action? DevicesChanged { add { } remove { } }
        public IReadOnlyList<AudioDeviceInfo> GetMicrophones() => [new("mic", "Mic", false, true)];
        public IReadOnlyList<AudioDeviceInfo> GetOutputs() => [new("ep", "Headphones", false, true)];
        public AudioDeviceInfo? ResolveMicrophone(string configuredId) => new("mic", "Mic", false, true);
        public IReadOnlyCollection<MicrophoneUser> GetMicrophoneUsers() => [];
        public HeadsetProfile GetHeadsetProfile() => HeadsetProfile.Unknown;
    }

    private sealed class SimpleDetector : IVoiceActivityDetector
    {
        public float Process(ReadOnlySpan<float> frame) => 0f;
        public void Reset() { }
        public void Dispose() { }
    }

    private sealed class CountingMedia : IMediaPlayback
    {
        public int Resumes;
        public void Pause(Func<string, bool> include) { }
        public void Resume() => Interlocked.Increment(ref Resumes);
    }
}
