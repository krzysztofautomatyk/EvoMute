using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Core;
using EvoMute.Updates;
using EvoMute.Updates.VelopackAdapter;

namespace EvoMute.UnitTests;

public sealed class SemVersionTests
{
    [Fact]
    public void Versions_are_ordered_as_semantic_versioning_says()
    {
        string[] ordered =
        [
            "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11",
            "1.0.0-rc.1", "1.0.0", "1.9.0", "1.10.0", "2.0.0-test.2", "2.0.0",
        ];
        var sorted = ordered.Reverse().Select(SemVersion.Parse).Order().Select(v => v.ToString());
        Assert.Equal(ordered, sorted);
    }

    [Fact]
    public void Build_metadata_is_ignored_and_nonsense_is_refused()
    {
        Assert.Equal(SemVersion.Parse("2.0.0"), SemVersion.Parse("2.0.0+abc123"));
        Assert.All(["", "2", "2.0", "2.0.0.1", "a.b.c", "2.0.0-", "-1.0.0"], text => Assert.False(SemVersion.TryParse(text, out _), text));
    }
}

public sealed class VelopackBackendTests
{
    [Theory]
    [InlineData(403, UpdateError.RateLimited)]
    [InlineData(429, UpdateError.RateLimited)]
    [InlineData(404, UpdateError.NotFound)]
    [InlineData(503, UpdateError.Server)]
    [InlineData(0, UpdateError.Offline)]
    public void Network_failures_have_names(int status, UpdateError expected)
    {
        var failure = new HttpRequestException("x", null, status == 0 ? null : (System.Net.HttpStatusCode)status);

        Assert.Equal(expected, VelopackBackend.Named(failure)?.Error);
    }

    [Fact]
    public void Every_processor_and_channel_has_a_feed_of_its_own()
    {
        Assert.Equal("win-x64-stable", VelopackBackend.ChannelName(Architecture.X64, UpdateChannel.Stable));
        Assert.Equal("win-arm64-beta", VelopackBackend.ChannelName(Architecture.Arm64, UpdateChannel.Beta));
    }
}

public sealed class UpdateCoordinatorTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("evomute-updates-").FullName;
    private readonly FakeBackend _backend = new();
    private readonly FakeHost _host = new();
    private readonly ManualTime _time = new();
    private UpdatePreferences _preferences = new(UpdateMode.NotifyOnly, UpdateChannel.Stable);

    public void Dispose() => Directory.Delete(_folder, true);

    private UpdateStore Store() => new(Path.Combine(_folder, "update.json"), NullLogger.Instance);

    private UpdateCoordinator Create() =>
        new(_backend, _host, Store(), () => _preferences, NullLogger.Instance, _time, () => 0.5);

    [Fact]
    public async Task A_newer_version_is_found_downloaded_verified_and_installed_after_audio_is_safe()
    {
        _backend.Latest = "2.0.1";
        var updates = Create();
        var phases = new List<UpdatePhase>();
        updates.Changed += s => phases.Add(s.Phase);

        await updates.CheckAsync(manual: true);
        Assert.Equal((UpdatePhase.Available, "2.0.1"), (updates.State.Phase, updates.State.Version?.ToString()));
        await updates.DownloadAsync();
        Assert.Equal(UpdatePhase.ReadyToInstall, updates.State.Phase);
        await updates.InstallAsync();

        Assert.Equal(["check", "keep", "download", "verify", "verify", "apply"], _backend.Calls);
        Assert.Equal(["prepare", "exit"], _host.Calls);
        Assert.Contains(UpdatePhase.Verifying, phases);
        Assert.Contains(UpdatePhase.WaitingForSafeAudio, phases);
        Assert.Equal("2.0.1", Store().Read().Pending?.To);
    }

    [Fact]
    public async Task Nothing_is_installed_when_audio_cannot_be_restored()
    {
        _backend.Latest = "2.0.1";
        _host.Safe = false;
        var updates = Create();
        await updates.CheckAsync(manual: true);
        await updates.DownloadAsync();

        await updates.InstallAsync();

        Assert.DoesNotContain("apply", _backend.Calls);
        Assert.Equal(["prepare", "cancel"], _host.Calls);
        Assert.Equal(UpdatePhase.RecoveryRequired, updates.State.Phase);
        Assert.Null(Store().Read().Pending);
    }

    [Fact]
    public async Task A_failed_installer_start_resumes_the_application()
    {
        _backend.Latest = "2.0.1";
        _backend.ApplyError = new IOException("locked");
        var updates = Create();
        await updates.CheckAsync(manual: true);
        await updates.DownloadAsync();

        await updates.InstallAsync();

        Assert.Equal(["prepare", "cancel"], _host.Calls);
        Assert.Equal(UpdatePhase.Failed, updates.State.Phase);
        Assert.Null(Store().Read().Pending);
    }

    [Theory]
    [InlineData(UpdateChannel.Stable, "2.1.0-beta.1", UpdatePhase.UpToDate)]
    [InlineData(UpdateChannel.Beta, "2.1.0-beta.1", UpdatePhase.Available)]
    [InlineData(UpdateChannel.Beta, "1.9.0", UpdatePhase.UpToDate)]
    [InlineData(UpdateChannel.Stable, "2.0.0", UpdatePhase.UpToDate)]
    public async Task Stable_never_gets_beta_and_nothing_is_downgraded(UpdateChannel channel, string latest, UpdatePhase expected)
    {
        _preferences = _preferences with { Channel = channel };
        _backend.Latest = latest;
        var updates = Create();

        await updates.CheckAsync(manual: true);

        Assert.Equal(expected, updates.State.Phase);
        Assert.Equal(channel, _backend.AskedChannel);
    }

    [Fact]
    public async Task Disabled_means_no_contact_and_manual_means_only_on_request()
    {
        _backend.Latest = "2.0.1";
        _preferences = _preferences with { Mode = UpdateMode.Disabled };
        var updates = Create();
        await updates.TickAsync();
        await updates.CheckAsync(manual: true);
        Assert.Empty(_backend.Calls);

        _preferences = _preferences with { Mode = UpdateMode.Manual };
        await updates.TickAsync();
        Assert.Empty(_backend.Calls);
        await updates.CheckAsync(manual: true);
        Assert.Equal(["check"], _backend.Calls);
    }

    [Fact]
    public async Task Checks_are_hours_apart_and_back_off_after_failures()
    {
        var updates = Create();
        await updates.TickAsync();
        await updates.TickAsync();
        _time.Advance(TimeSpan.FromHours(5));
        await updates.TickAsync();
        Assert.Single(_backend.Calls);
        _time.Advance(TimeSpan.FromHours(2));
        await updates.TickAsync();
        Assert.Equal(2, _backend.Calls.Count);

        _backend.CheckError = new UpdateException(UpdateError.RateLimited);
        _time.Advance(TimeSpan.FromHours(7));
        await updates.TickAsync();
        Assert.Equal((UpdatePhase.Failed, UpdateError.RateLimited), (updates.State.Phase, updates.State.Error));
        var first = updates.State.NextCheck - _time.GetUtcNow();
        _time.Advance(first!.Value);
        await updates.TickAsync();
        Assert.True(updates.State.NextCheck - _time.GetUtcNow() > first);
    }

    [Fact]
    public async Task A_network_failure_is_named_and_harmless()
    {
        _backend.CheckError = new UpdateException(UpdateError.Offline);
        var updates = Create();

        await updates.CheckAsync(manual: true);

        Assert.Equal((UpdatePhase.Failed, UpdateError.Offline), (updates.State.Phase, updates.State.Error));
        Assert.Empty(_host.Calls);
    }

    [Fact]
    public async Task A_corrupt_or_cancelled_download_is_not_ready()
    {
        _backend.Latest = "2.0.1";
        var updates = Create();
        await updates.CheckAsync(manual: true);
        _backend.VerifyError = new InvalidDataException("checksum");
        await updates.DownloadAsync();
        Assert.Equal((UpdatePhase.Failed, UpdateError.Corrupt), (updates.State.Phase, updates.State.Error));
        await updates.InstallAsync();
        Assert.Empty(_host.Calls);

        _backend.VerifyError = null;
        _backend.Hold = new TaskCompletionSource();
        await updates.CheckAsync(manual: true);
        var download = updates.DownloadAsync();
        await updates.DownloadAsync(); // a second one at the same time does nothing
        updates.CancelDownload();
        await download;
        Assert.Equal(UpdatePhase.Available, updates.State.Phase);
        Assert.Equal(2, _backend.Calls.Count(c => c == "download"));
    }

    [Fact]
    public async Task Skipping_and_postponing_silence_the_notification_only()
    {
        _backend.Latest = "2.0.1";
        var updates = Create();
        await updates.CheckAsync(manual: false);
        Assert.True(updates.ShouldNotify);

        updates.RemindLater();
        Assert.False(updates.ShouldNotify);
        _time.Advance(TimeSpan.FromDays(2));
        Assert.True(updates.ShouldNotify);

        updates.SkipVersion();
        var skippedCheck = Create();
        await skippedCheck.CheckAsync(manual: false);
        Assert.False(skippedCheck.ShouldNotify);
        Assert.Equal(UpdatePhase.UpToDate, skippedCheck.State.Phase);
        await skippedCheck.CheckAsync(manual: true);
        Assert.Equal(UpdatePhase.Available, skippedCheck.State.Phase);
    }

    [Fact]
    public async Task Unsigned_backend_never_auto_installs_when_idle()
    {
        _backend.Latest = "2.0.1";
        _backend.VerifiesPublisher = false;
        _preferences = _preferences with { Mode = UpdateMode.InstallWhenIdle };
        var updates = Create();

        await updates.TickAsync();

        Assert.Equal(UpdatePhase.ReadyToInstall, updates.State.Phase);
        Assert.Empty(_host.Calls);
    }

    [Fact]
    public async Task Automatic_modes_download_but_install_only_when_chosen_and_idle()
    {
        _backend.Latest = "2.0.1";
        _preferences = _preferences with { Mode = UpdateMode.Download };
        var updates = Create();
        await updates.TickAsync();
        Assert.Equal(UpdatePhase.ReadyToInstall, updates.State.Phase);
        Assert.Empty(_host.Calls);

        _preferences = _preferences with { Mode = UpdateMode.InstallWhenIdle };
        _host.IsIdle = false;
        await updates.TickAsync();
        Assert.Empty(_host.Calls);
        _host.IsIdle = true;
        await updates.TickAsync();
        Assert.Equal(["prepare", "exit"], _host.Calls);
    }

    [Fact]
    public async Task A_copy_that_is_not_installed_cannot_update()
    {
        _backend.IsSupported = false;
        var updates = Create();
        await updates.CheckAsync(manual: true);
        Assert.Equal(UpdatePhase.Unsupported, updates.State.Phase);
        Assert.Empty(_backend.Calls);
    }

    [Fact]
    public void A_healthy_start_of_the_new_version_completes_the_update()
    {
        Store().Write(new UpdateRecord { Pending = new("2.0.0", "2.0.1") });

        Assert.Equal(StartAction.Verify, UpdateStartup.OnStart(Store(), SemVersion.Parse("2.0.1")));
        UpdateStartup.ConfirmHealthy(Store(), _time.GetUtcNow());

        var record = Store().Read();
        Assert.Null(record.Pending);
        Assert.Equal(("2.0.0", "2.0.1", UpdateOutcome.Installed), (record.History[0].From, record.History[0].To, record.History[0].Outcome));
    }

    [Fact]
    public void A_new_version_that_keeps_dying_is_rolled_back_once()
    {
        Store().Write(new UpdateRecord { Pending = new("2.0.0", "2.0.1") });
        var next = SemVersion.Parse("2.0.1");

        Assert.Equal(StartAction.Verify, UpdateStartup.OnStart(Store(), next));
        Assert.Equal(StartAction.Verify, UpdateStartup.OnStart(Store(), next));
        Assert.Equal(StartAction.RollBack, UpdateStartup.OnStart(Store(), next));
        Assert.Equal(StartAction.RollBack, UpdateStartup.OnStart(Store(), next)); // the first way back failed
        Assert.Equal(StartAction.Normal, UpdateStartup.OnStart(Store(), next)); // and the second: no loop

        Assert.Equal(StartAction.Normal, UpdateStartup.OnStart(Store(), SemVersion.Parse("2.0.0")));
        var record = Store().Read();
        Assert.Null(record.Pending);
        Assert.Equal("2.0.1", record.Skipped);
        Assert.Equal(UpdateOutcome.RolledBack, record.History[0].Outcome);
    }

    [Fact]
    public void Closing_a_new_version_in_the_ordinary_way_does_not_count_against_it()
    {
        Store().Write(new UpdateRecord { Pending = new("2.0.0", "2.0.1") });
        var next = SemVersion.Parse("2.0.1");

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(StartAction.Verify, UpdateStartup.OnStart(Store(), next));
            UpdateStartup.ExitedCleanly(Store());
        }
    }

    [Fact]
    public void A_new_version_that_fails_while_starting_is_started_again()
    {
        List<Exception> restarts = [];

        var code = UpdateStartup.Guard(StartAction.Verify, () => throw new InvalidOperationException("broken"), restarts.Add);

        Assert.Equal(1, code);
        Assert.Equal("broken", Assert.Single(restarts).Message);
        Assert.Throws<InvalidOperationException>(
            () => UpdateStartup.Guard(StartAction.Normal, () => throw new InvalidOperationException(), restarts.Add));
        Assert.Single(restarts);
    }

    [Fact]
    public void An_installation_that_did_not_happen_is_recorded_as_failed()
    {
        Store().Write(new UpdateRecord { Pending = new("2.0.0", "2.0.1") });

        Assert.Equal(StartAction.Normal, UpdateStartup.OnStart(Store(), SemVersion.Parse("2.0.0")));

        Assert.Equal(UpdateOutcome.Failed, Store().Read().History[0].Outcome);
    }

    [Fact]
    public async Task The_previous_version_comes_back_only_after_audio_is_safe_and_is_not_offered_again()
    {
        _backend.Previous = SemVersion.Parse("1.9.0");
        var updates = Create();
        _host.Safe = false;
        await updates.RollBackAsync();
        Assert.DoesNotContain("rollback", _backend.Calls);

        _host.Safe = true;
        await updates.RollBackAsync();
        Assert.Contains("rollback", _backend.Calls);
        Assert.Equal("2.0.0", Store().Read().Skipped);
        Assert.Empty(Store().Read().History); // not before the old version really runs

        Assert.Equal(StartAction.Normal, UpdateStartup.OnStart(Store(), SemVersion.Parse("1.9.0")));
        var entry = Store().Read().History[0];
        Assert.Equal(("1.9.0", "2.0.0", UpdateOutcome.RolledBack), (entry.From, entry.To, entry.Outcome));
        Assert.NotNull(entry.At);
    }

    [Fact]
    public async Task Reading_while_writing_loses_nothing()
    {
        var store = Store();
        store.Write(new UpdateRecord { Skipped = "9.9.9" });
        var writer = Task.Run(() =>
        {
            for (var i = 0; i < 300; i++)
            {
                store.Write(new UpdateRecord { Skipped = "9.9.9" });
            }
        }, TestContext.Current.CancellationToken);
        var lost = 0;
        while (!writer.IsCompleted)
        {
            lost += store.Read().Skipped == "9.9.9" ? 0 : 1;
        }

        await writer;
        Assert.Equal((0, "9.9.9"), (lost, store.Read().Skipped));
    }

    [Fact]
    public async Task A_package_changed_after_the_download_is_not_installed()
    {
        _backend.Latest = "2.0.1";
        var updates = Create();
        await updates.CheckAsync(manual: true);
        await updates.DownloadAsync();
        _backend.VerifyError = new InvalidDataException("changed on disk");

        await updates.InstallAsync();

        Assert.DoesNotContain("apply", _backend.Calls);
        Assert.Equal((UpdatePhase.Failed, UpdateError.Corrupt), (updates.State.Phase, updates.State.Error));
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080/feed", true)]
    [InlineData("http://127.0.0.1.example.com/feed", false)]
    [InlineData("http://127.0.0.1@example.com/feed", false)]
    [InlineData(@"C:\feed", false)]
    public void Only_this_computer_may_serve_a_test_feed_over_http(string feed, bool local) =>
        Assert.Equal(local, VelopackBackend.IsLocalWeb(feed));

    [Fact]
    public void A_damaged_state_file_is_started_afresh()
    {
        File.WriteAllText(Path.Combine(_folder, "update.json"), "{ not json");
        Assert.Empty(Store().Read().History);
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FakeBackend : IUpdateBackend
    {
        public List<string> Calls { get; } = [];
        public bool IsSupported { get; set; } = true;
        public bool VerifiesPublisher { get; set; } = true;
        public SemVersion CurrentVersion => SemVersion.Parse("2.0.0");
        public SemVersion? Previous { get; set; }
        public SemVersion? PreviousVersion => Previous;
        public string? Latest { get; set; }
        public UpdateChannel AskedChannel { get; private set; }
        public Exception? CheckError { get; set; }
        public Exception? VerifyError { get; set; }
        public Exception? ApplyError { get; set; }
        public TaskCompletionSource? Hold { get; set; }

        public Task<UpdateRelease?> CheckAsync(UpdateChannel channel, CancellationToken cancel)
        {
            Calls.Add("check");
            AskedChannel = channel;
            return CheckError is not null ? Task.FromException<UpdateRelease?>(CheckError)
                : Task.FromResult(Latest is null ? null : new UpdateRelease(SemVersion.Parse(Latest), 1000, "notes"));
        }

        public async Task DownloadAsync(UpdateRelease release, Action<int> progress, CancellationToken cancel)
        {
            Calls.Add("download");
            progress(50);
            if (Hold is not null)
            {
                await Hold.Task.WaitAsync(cancel);
            }
        }

        public Task VerifyAsync(UpdateRelease release, CancellationToken cancel)
        {
            Calls.Add("verify");
            return VerifyError is null ? Task.CompletedTask : Task.FromException(VerifyError);
        }

        public void KeepCurrentForRollback() => Calls.Add("keep");

        public void ApplyAfterExit(UpdateRelease release)
        {
            if (ApplyError is not null)
            {
                throw ApplyError;
            }

            Calls.Add("apply");
        }

        public void RollBackAfterExit() => Calls.Add("rollback");
    }

    private sealed class FakeHost : IUpdateHost
    {
        public List<string> Calls { get; } = [];
        public bool Safe { get; set; } = true;
        public bool IsIdle { get; set; } = true;

        public Task<bool> PrepareAsync()
        {
            Calls.Add("prepare");
            return Task.FromResult(Safe);
        }

        public void Cancel() => Calls.Add("cancel");

        public void Exit() => Calls.Add("exit");
    }
}
