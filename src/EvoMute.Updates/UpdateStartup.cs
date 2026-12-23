namespace EvoMute.Updates;

public enum StartAction
{
    Normal,

    /// <summary>The first starts of a new version; call <see cref="UpdateStartup.ConfirmHealthy"/> once it works.</summary>
    Verify,

    /// <summary>The new version did not get that far several times.</summary>
    RollBack,
}

/// <summary>
/// The health check after an update. It runs inside the new version, as the first thing it does: only a version that
/// cannot get even that far (a missing runtime, a damaged file) is not rolled back by it.
/// </summary>
public static class UpdateStartup
{
    private const int MaxStarts = 2;
    private const int MaxRollBacks = 2;

    public static StartAction OnStart(UpdateStore store, SemVersion current)
    {
        var record = store.Read();
        if (record.Pending is not { } pending)
        {
            return StartAction.Normal;
        }

        if (current.ToString() != pending.To)
        {
            // Back on the old version: the rollback worked, or the installation never happened.
            var outcome = pending.RollingBack ? UpdateOutcome.RolledBack : UpdateOutcome.Failed;
            store.Write((record with { Pending = null, Skipped = pending.RollingBack ? pending.To : record.Skipped })
                .Add(new(pending.From, pending.To, outcome, DateTimeOffset.UtcNow)));
            return StartAction.Normal;
        }

        // Asked for by the user (no start counted) and failed, or given up: trying for ever would loop.
        if (pending.RollingBack && (pending.Starts <= MaxStarts || pending.Starts >= MaxStarts + MaxRollBacks))
        {
            return StartAction.Normal;
        }

        var starts = pending.Starts + 1;
        var rollBack = starts > MaxStarts;
        store.Write(record with { Pending = pending with { Starts = starts, RollingBack = rollBack } });
        return rollBack ? StartAction.RollBack : StartAction.Verify;
    }

    /// <summary>The version ran and was closed before it could be confirmed; that says nothing against it.</summary>
    public static void ExitedCleanly(UpdateStore store)
    {
        var record = store.Read();
        if (record.Pending is { Starts: > 0, RollingBack: false } pending)
        {
            store.Write(record with { Pending = pending with { Starts = pending.Starts - 1 } });
        }
    }

    /// <summary>A new version that fails is started again, so that the way back does not wait for the user.</summary>
    public static int Guard(StartAction start, Func<int> run, Action<Exception> restart)
    {
        try
        {
            return run();
        }
        catch (Exception e) when (start != StartAction.Normal)
        {
            // Reached only after everything "run" held, the single instance mutex above all, is released.
            restart(e);
            return 1;
        }
    }

    public static void ConfirmHealthy(UpdateStore store, DateTimeOffset now)
    {
        var record = store.Read();
        if (record.Pending is { } pending)
        {
            store.Write((record with { Pending = null }).Add(new(pending.From, pending.To, UpdateOutcome.Installed, now)));
        }
    }
}
