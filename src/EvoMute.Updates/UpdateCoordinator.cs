using Microsoft.Extensions.Logging;
using EvoMute.Core;

namespace EvoMute.Updates;

/// <summary>Decides when to look for, fetch and install a new version. One operation at a time.</summary>
public sealed class UpdateCoordinator(
    IUpdateBackend backend,
    IUpdateHost host,
    UpdateStore store,
    Func<UpdatePreferences> preferences,
    ILogger logger,
    TimeProvider? time = null,
    Func<double>? random = null)
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromHours(24);
    private static readonly TimeSpan RemindDelay = TimeSpan.FromDays(1);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Func<double> _random = random ?? Random.Shared.NextDouble;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _download;
    private int _failures;
    private bool _downloaded;

    public UpdateState State { get; private set; } = new()
    {
        Phase = backend.IsSupported ? UpdatePhase.Idle : UpdatePhase.Unsupported,
        LastChecked = store.Read().LastChecked,
    };

    /// <summary>Raised on the thread that runs the operation.</summary>
    public event Action<UpdateState>? Changed;

    public SemVersion CurrentVersion => backend.CurrentVersion;

    public SemVersion? PreviousVersion => backend.IsSupported ? backend.PreviousVersion : null;

    public UpdateRecord Record => store.Read();

    public bool ShouldNotify
    {
        get
        {
            var record = store.Read();
            return State.Phase is UpdatePhase.Available or UpdatePhase.ReadyToInstall
                && record.Skipped != State.Version.ToString()
                && !(record.RemindAfter > _time.GetUtcNow());
        }
    }

    /// <summary>Call every few minutes: does what the chosen mode asks for when it is due.</summary>
    public async Task TickAsync()
    {
        var mode = preferences().Mode;
        if (!backend.IsSupported || mode is UpdateMode.Disabled or UpdateMode.Manual)
        {
            return;
        }

        if (State.Phase != UpdatePhase.ReadyToInstall && !(State.NextCheck > _time.GetUtcNow()))
        {
            await CheckAsync(manual: false).ConfigureAwait(false);
        }

        if (mode >= UpdateMode.Download && State.Phase == UpdatePhase.Available)
        {
            await DownloadAsync().ConfigureAwait(false);
        }

        if (mode == UpdateMode.InstallWhenIdle && State.Phase == UpdatePhase.ReadyToInstall && host.IsIdle && backend.VerifiesPublisher)
        {
            await InstallAsync().ConfigureAwait(false);
        }
    }

    public Task CheckAsync(bool manual) => RunAsync(async () =>
    {
        var chosen = preferences();
        if (!backend.IsSupported || chosen.Mode == UpdateMode.Disabled)
        {
            return;
        }

        Publish(State with { Phase = UpdatePhase.Checking, Error = UpdateError.None });
        _downloaded = false;
        try
        {
            var release = await backend.CheckAsync(chosen.Channel, CancellationToken.None).ConfigureAwait(false);
            var record = store.Read() with { LastChecked = _time.GetUtcNow() };
            store.Write(record);
            _failures = 0;

            // Whatever the source says: no prerelease on stable, nothing older, and nothing skipped unless asked.
            var offered = release is not null
                && release.Version.CompareTo(backend.CurrentVersion) > 0
                && (chosen.Channel == UpdateChannel.Beta || !release.Version.IsPrerelease)
                && (manual || record.Skipped != release.Version.ToString());
            Publish(State with
            {
                Phase = offered ? UpdatePhase.Available : UpdatePhase.UpToDate,
                Release = offered ? release : null,
                LastChecked = record.LastChecked,
                NextCheck = After(CheckInterval),
            });
        }
        catch (Exception e)
        {
            var delay = TimeSpan.FromTicks(Math.Min(FirstRetry.Ticks << Math.Min(_failures++, 10), LongestRetry.Ticks));
            Fail(e, "check", State with { NextCheck = After(delay) });
        }
    });

    public Task DownloadAsync() => RunAsync(async () =>
    {
        if (State.Phase != UpdatePhase.Available || State.Release is not { } release)
        {
            return;
        }

        using var cancel = _download = new CancellationTokenSource();
        Publish(State with { Phase = UpdatePhase.Downloading, Progress = 0 });
        try
        {
            backend.KeepCurrentForRollback(); // first: downloading removes the package of this version
            await backend.DownloadAsync(release, p => Publish(State with { Progress = p }), cancel.Token).ConfigureAwait(false);
            Publish(State with { Phase = UpdatePhase.Verifying });
            await backend.VerifyAsync(release, cancel.Token).ConfigureAwait(false);
            _downloaded = true;
            Publish(State with { Phase = UpdatePhase.ReadyToInstall });
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Publish(State with { Phase = UpdatePhase.Available, Progress = 0 });
        }
        catch (Exception e)
        {
            Fail(e, "download", State);
        }
        finally
        {
            _download = null;
        }
    });

    public void CancelDownload()
    {
        try
        {
            _download?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It just ended.
        }
    }

    public Task InstallAsync() => RunAsync(async () =>
    {
        if (!_downloaded || State.Release is not { } release)
        {
            return;
        }

        await ReplaceAsync(
            release.Version,
            () => backend.ApplyAfterExit(release),
            () => backend.VerifyAsync(release, CancellationToken.None)).ConfigureAwait(false);
    });

    /// <summary>Back to the version before the last update, on the user's request.</summary>
    public Task RollBackAsync() => RunAsync(async () =>
    {
        if (backend.IsSupported && backend.PreviousVersion is { } previous)
        {
            await ReplaceAsync(previous, backend.RollBackAfterExit).ConfigureAwait(false);
        }
    });

    public void SkipVersion()
    {
        if (State.Version is { } version)
        {
            store.Write(store.Read() with { Skipped = version.ToString() });
            Publish(State);
        }
    }

    public void RemindLater()
    {
        store.Write(store.Read() with { RemindAfter = _time.GetUtcNow() + RemindDelay });
        Publish(State);
    }

    private async Task ReplaceAsync(SemVersion target, Action start, Func<Task>? verifyBeforeApply = null)
    {
        var before = State.Phase;
        Publish(State with { Phase = UpdatePhase.WaitingForSafeAudio, Error = UpdateError.None });
        var from = backend.CurrentVersion;
        var record = store.Read();
        try
        {
            if (!await host.PrepareAsync().ConfigureAwait(false))
            {
                logger.LogError("Not installing {Version}: audio could not be restored", target);
                host.Cancel();
                Publish(State with { Phase = UpdatePhase.RecoveryRequired });
                return;
            }

            if (verifyBeforeApply is not null)
            {
                try
                {
                    // Re-verify immediately before applying (after PrepareAsync) to shrink the TOCTOU window.
                    await verifyBeforeApply().ConfigureAwait(false);
                }
                catch (Exception e)
                {
                    _downloaded = false;
                    host.Cancel();
                    Fail(e, "verify", State);
                    return;
                }
            }

            Publish(State with { Phase = UpdatePhase.Installing });
            var older = target.CompareTo(from) < 0;
            store.Write(record with
            {
                // Going back on purpose: the version left behind is not offered again, and the history is written by
                // the old version once it runs, as after an automatic rollback.
                Skipped = older ? from.ToString() : record.Skipped,
                Pending = older
                    ? new(target.ToString(), from.ToString(), RollingBack: true)
                    : new(from.ToString(), target.ToString()),
            });
            logger.LogInformation("Replacing {From} with {To}", from, target);
            start();
            host.Exit();
        }
        catch (Exception e)
        {
            store.Write(record);
            host.Cancel();
            Fail(e, "install", State with { Phase = before });
        }
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await operation().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Spread out, so that many computers do not ask at the same moment.
    private DateTimeOffset After(TimeSpan delay) => _time.GetUtcNow() + delay * (0.9 + 0.2 * _random());

    // Nothing that goes wrong here may reach the muting: every failure ends as a state.
    private void Fail(Exception e, string operation, UpdateState state)
    {
        logger.LogWarning(e, "Update {Operation} failed", operation);
        Publish(state with { Phase = UpdatePhase.Failed, Error = Classify(e) });
    }

    private static UpdateError Classify(Exception e) => e switch
    {
        UpdateException named => named.Error,
        TaskCanceledException or TimeoutException => UpdateError.Timeout,
        InvalidDataException => UpdateError.Corrupt,
        FileNotFoundException or DirectoryNotFoundException => UpdateError.NotFound,
        IOException io when (io.HResult & 0xFFFF) is 39 or 112 => UpdateError.DiskFull, // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
        UnauthorizedAccessException => UpdateError.NoPermission,
        _ => UpdateError.Other,
    };

    private void Publish(UpdateState state)
    {
        State = state;
        Changed?.Invoke(state);
    }
}
