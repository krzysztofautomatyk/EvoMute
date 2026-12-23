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
/// The health check after an update. It runs inside the new version, so a version that cannot even start this far is not
/// rolled back by it.
/// </summary>
public static class UpdateStartup
{
    private const int MaxStarts = 2;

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

        if (pending.RollingBack)
        {
            return StartAction.Normal; // tried once; trying again would loop
        }

        var starts = pending.Starts + 1;
        var rollBack = starts > MaxStarts;
        store.Write(record with { Pending = pending with { Starts = starts, RollingBack = rollBack } });
        return rollBack ? StartAction.RollBack : StartAction.Verify;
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
