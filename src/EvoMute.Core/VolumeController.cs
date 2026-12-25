using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace EvoMute.Core;

/// <summary>One change EvoMute made to the system, with what is needed to undo it.</summary>
public sealed class MuteEntry
{
    public required string DeviceId { get; init; }

    /// <summary>Null for a whole endpoint.</summary>
    public string? SessionInstanceId { get; init; }

    public string? SessionPersistentId { get; init; }

    public bool PriorMute { get; init; }

    public float PriorVolume { get; set; }

    /// <summary>True when silenced by the mute flag, false when the volume was lowered.</summary>
    public bool AppliedMute { get; init; }

    public float AppliedVolume { get; set; }

    /// <summary>The volume is on its way from <see cref="AppliedVolume"/> to <see cref="PriorVolume"/>.</summary>
    public bool Fading { get; set; }

    /// <summary>The device rounds the volume coarsely.</summary>
    public bool Coarse { get; init; }

    public DateTimeOffset CreatedUtc { get; init; }

    /// <summary>Volume read back after our latest write; unknown after a crash.</summary>
    [JsonIgnore]
    public float? LastWritten { get; set; }

    /// <summary>The device refused the change; it is tried again while the mute lasts.</summary>
    [JsonIgnore]
    public bool ApplyFailed { get; set; }

    [JsonIgnore]
    public bool UndoFailureLogged { get; set; }

    /// <summary>Our mute was seen in effect, so a later "not muted" is the user's doing.</summary>
    public bool Confirmed { get; set; }

    /// <summary>When a confirmed mute was first seen gone.</summary>
    [JsonIgnore]
    public long? UnmutedSince { get; set; }

    /// <summary>A fade removed our mute, so a mute seen afterwards is the user's own.</summary>
    [JsonIgnore]
    public bool Unmuted { get; set; }
}

public sealed record JournalDocument(int OwnerProcessId, IReadOnlyList<MuteEntry> Entries);

/// <summary>Durable record of the changes in force. It is written before the system is touched.</summary>
public sealed class RecoveryJournal(string path, ILogger<RecoveryJournal> logger)
{
    /// <summary>Null when there is none or it is damaged.</summary>
    /// <exception cref="IOException">The file is temporarily locked.</exception>
    public JournalDocument? Read()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllBytes(path), CoreJsonContext.Default.JournalDocument)
                : null;
        }
        catch (JsonException e)
        {
            logger.LogError(e, "The recovery journal is damaged");
            try
            {
                File.Copy(path, path + ".bad", overwrite: true);
            }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
            {
                // Best effort backup of corrupt journal.
            }

            return null;
        }
    }

    public void Write(IReadOnlyList<MuteEntry> entries)
    {
        if (entries.Count == 0)
        {
            AtomicFile.Delete(path);
            return;
        }

        var document = new JournalDocument(Environment.ProcessId, entries);
        AtomicFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(document, CoreJsonContext.Default.JournalDocument));
    }
}

public sealed record MuteOptions(string OutputDeviceId, MuteMode Mode, int DuckPercent, IReadOnlyList<ApplicationRule> Rules)
{
    public static MuteOptions From(AppSettings s) =>
        new(s.OutputDeviceId, s.MuteMode, s.MutedVolumePercent, s.Rules);
}

/// <summary>
/// Silences and restores the output. What the user changes in the meantime always wins.
/// Not thread-safe; owned by the coordinator's worker thread.
/// </summary>
public sealed class VolumeController
{
    /// <summary>Devices round the volume to their own steps, so exact comparison is not possible.</summary>
    private const float Tolerance = 0.035f;

    /// <summary>Bluetooth headsets have as few as 16 steps and apply them late.</summary>
    private const float CoarseTolerance = 0.07f;

    /// <summary>A device switching profiles may report "not muted" for a moment.</summary>
    public static readonly TimeSpan UnmuteSettleTime = TimeSpan.FromMilliseconds(400);

    private static readonly TimeSpan MaxEntryAge = TimeSpan.FromDays(30);

    private readonly IAudioOutputs _outputs;
    private readonly RecoveryJournal _journal;
    private readonly ILogger<VolumeController> _logger;
    private readonly List<MuteEntry> _entries = [];

    /// <summary>Targets already handled in this mute period, so that a user's unmute is not undone.</summary>
    private readonly HashSet<string> _seen = [];

    private MuteOptions? _active;
    private bool _journalDirty;

    /// <summary>The user took over a target during the current look; its entry is gone.</summary>
    private bool _released;

    /// <summary>False only for the first look at the sessions of a mute period.</summary>
    private bool _extending;
    private (bool Pending, int? Owner) _recovery;
    private MuteOptions? _deferred; // asked for while the journal of an earlier process could not be read
    private long _fadeStart;
    private int _fadeMs;

    /// <summary>The clock of fades and settle times; tests move it forward instead of waiting.</summary>
    internal TimeProvider Time { get; init; } = TimeProvider.System;

    public VolumeController(IAudioOutputs outputs, RecoveryJournal journal, ILogger<VolumeController> logger)
    {
        _outputs = outputs;
        _journal = journal;
        _logger = logger;
    }

    /// <summary>Changes that could not be undone yet, e.g. because the device is unplugged.</summary>
    public bool HasPending => _entries.Count > 0 || _journalDirty || _recovery.Pending;

    /// <summary>
    /// Like <see cref="HasPending"/>, but without applications that are closed: only their next start can undo
    /// those changes, and the journal keeps them for whichever version runs then.
    /// </summary>
    public bool BlocksInstallation => _journalDirty || _recovery.Pending || _entries.Exists(e => !WaitsForApplication(e));

    private bool WaitsForApplication(MuteEntry entry)
    {
        if (entry.SessionInstanceId is null)
        {
            return false;
        }

        try
        {
            using var endpoint = _outputs.OpenEndpoint(entry.DeviceId);
            if (endpoint is null)
            {
                return false; // unplugged: it may well be playing there again in a moment
            }

            var sessions = _outputs.OpenSessions(entry.DeviceId);
            try
            {
                return !sessions.Any(s => s.InstanceId == entry.SessionInstanceId
                    || (!string.IsNullOrEmpty(entry.SessionPersistentId) && s.PersistentId == entry.SessionPersistentId));
            }
            finally
            {
                DisposeAll(sessions);
            }
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>False when the configured output is not connected, so that nothing can be muted.</summary>
    public bool HasTarget { get; private set; } = true;

    public bool IsActive => _active is not null || _deferred is not null;

    /// <summary>How many applications are muted or lowered one by one; 0 when the whole output is.</summary>
    public int ChangedApplications
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _entries.Count; i++)
            {
                var id = _entries[i].SessionPersistentId;
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                var duplicate = false;
                for (var j = 0; j < i; j++)
                {
                    if (_entries[j].SessionPersistentId == id)
                    {
                        duplicate = true;
                        break;
                    }
                }

                if (!duplicate)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// What an earlier process left and cannot be undone yet becomes this one's own, so that the watchdog of this process,
    /// which acts on its journal only, goes on with it. For the running program, not for a process that only restores.
    /// </summary>
    public bool AdoptsJournal { get; set; }

    /// <summary>Undoes what a previous process left behind.</summary>
    /// <param name="ownerProcessId">Only act on a journal written by this process, if given.</param>
    public void Recover(int? ownerProcessId = null)
    {
        JournalDocument? document;
        try
        {
            document = _journal.Read();
            _recovery = default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "The recovery journal is locked; trying again");
            _recovery = (true, ownerProcessId);
            return;
        }

        if (document is null || (ownerProcessId is { } id && id != document.OwnerProcessId))
        {
            return;
        }

        _entries.Clear();
        _entries.AddRange(document.Entries.Where(e => e is not null && DateTimeOffset.UtcNow - e.CreatedUtc < MaxEntryAge));
        if (document.Entries.Count > 0 && _entries.Count == 0)
        {
            SaveJournal(); // all entries expired past MaxEntryAge; clear stale file
            return;
        }

        _logger.LogWarning("Recovering {Count} audio change(s) left by process {Pid}", _entries.Count, document.OwnerProcessId);
        RestoreNow();
        if (AdoptsJournal && _entries.Count > 0 && document.OwnerProcessId != Environment.ProcessId)
        {
            SaveJournal();
        }
    }

    /// <summary>
    /// For a process that outlives the one that muted: undoes what that one left, and tries again until nothing is
    /// left, for example until a closed application is started again.
    /// </summary>
    /// <param name="ownerProcessId">The process whose journal may be taken over.</param>
    /// <param name="wait">Waits for the given time; true ends the attempts.</param>
    /// <param name="attempt">
    /// Runs one attempt, or returns false because somebody else looks after the audio now. True without running it
    /// means "not now, ask again".
    /// </param>
    public void RecoverUntilDone(int ownerProcessId, Func<TimeSpan, bool> wait, Func<Action, bool> attempt)
    {
        var taken = false;
        void Step()
        {
            if (taken)
            {
                RetryRecovery(ownerProcessId);
            }
            else
            {
                taken = true;
                Recover(ownerProcessId);
            }
        }

        var delay = TimeSpan.FromSeconds(1);
        while (attempt(Step) && (!taken || HasPending) && !wait(delay))
        {
            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
        }
    }

    // Time has passed: another instance or "--restore" may have dealt with the journal, and what is in memory would then
    // undo a mute the user has set since. Only while the journal is still the one taken over is it acted on.
    private void RetryRecovery(int ownerProcessId)
    {
        if (!_recovery.Pending)
        {
            JournalDocument? document;
            try
            {
                document = _journal.Read();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return; // next time
            }

            if (document is null || (document.OwnerProcessId != ownerProcessId && document.OwnerProcessId != Environment.ProcessId))
            {
                _entries.Clear();
                _journalDirty = false;
                return;
            }
        }

        RestoreNow();
    }

    public void Mute(MuteOptions options)
    {
        if (_recovery.Pending)
        {
            Recover(_recovery.Owner);
            if (_recovery.Pending)
            {
                _deferred = options; // a new journal would replace the one that has not been read; Refresh tries again
                return;
            }
        }

        _deferred = null;

        _active = options;
        _seen.Clear();
        ReapplyFading();
        _extending = false;
        Refresh();
        _extending = true;
    }

    /// <summary>Extends an active mute to outputs and sessions that appeared since.</summary>
    public void Refresh()
    {
        if (_deferred is { } asked)
        {
            Mute(asked);
            return;
        }

        if (_active is not { } options)
        {
            return;
        }

        IReadOnlyList<IAudioEndpoint> targets;
        try
        {
            targets = _outputs.OpenTargets(options.OutputDeviceId);
        }
        catch (COMException e)
        {
            _logger.LogWarning("Outputs could not be opened (0x{Code:X8}); trying again", e.HResult);
            return;
        }

        HasTarget = targets.Count > 0;
        _released = false;
        var sessions = new List<(IAudioSession Session, string DeviceId)>();
        try
        {
            var apply = new List<(MuteEntry Entry, Action Change)>();
            var known = _entries.ToHashSet();
            foreach (var endpoint in targets)
            {
                try
                {
                    if (!ApplicationRules.NeedSessions(options.Rules, options.Mode))
                    {
                        PlanEndpoint(endpoint, options, apply);
                        continue;
                    }

                    foreach (var session in _outputs.OpenSessions(endpoint.Id))
                    {
                        sessions.Add((session, endpoint.Id));
                    }

                    var alive = sessions.Where(s => s.DeviceId == endpoint.Id).Select(s => s.Session).ToList();
                    foreach (var session in alive)
                    {
                        try
                        {
                            PlanSession(session, endpoint.Id, options, alive, apply);
                        }
                        catch (COMException e)
                        {
                            _logger.LogWarning("An application could not be read (0x{Code:X8}); trying again", e.HResult);
                        }
                    }
                }
                catch (COMException e)
                {
                    // One disappearing device or application must not disturb the others or the microphone.
                    _logger.LogWarning("An output could not be read (0x{Code:X8}); trying again", e.HResult);
                }
            }

            if (_entries.Exists(e => !known.Contains(e)))
            {
                try
                {
                    _journal.Write(_entries); // a failure here must stop the changes below
                }
                catch
                {
                    _entries.RemoveAll(e => !known.Contains(e));
                    throw;
                }

                _journalDirty = false;
            }
            else if (_released)
            {
                SaveJournal();
            }

            foreach (var (entry, change) in apply)
            {
                try
                {
                    change();
                    entry.ApplyFailed = false;
                }
                catch (COMException e)
                {
                    _logger.LogWarning("An output refused the change (0x{Code:X8}); trying again", e.HResult);
                    entry.ApplyFailed = true;
                }
            }
        }
        finally
        {
            sessions.ForEach(s => s.Session.Dispose());
            DisposeAll(targets);
        }
    }

    /// <summary>Starts the restore; call <see cref="StepRestore"/> until it returns true.</summary>
    public void BeginRestore(int fadeMs)
    {
        _active = null;
        _deferred = null;
        _fadeMs = fadeMs;
        if (fadeMs > 0)
        {
            try
            {
                StartFades();
            }
            catch (COMException e)
            {
                _logger.LogWarning("Fading is not possible (0x{Code:X8}); restoring at once", e.HResult);
                RestoreNow();
                return;
            }
        }

        if (_entries.Exists(e => e.Fading))
        {
            Restore(e => !e.Fading);
            _fadeStart = Time.GetTimestamp();
        }
        else
        {
            RestoreNow();
        }
    }

    public bool StepRestore()
    {
        var progress = Math.Min(1, Time.GetElapsedTime(_fadeStart).TotalMilliseconds / Math.Max(1, _fadeMs));
        if (progress >= 1 || !_entries.Exists(e => e.Fading))
        {
            RestoreNow();
            return true;
        }

        foreach (var entry in _entries.Where(e => e.Fading))
        {
            try
            {
                using var endpoint = _outputs.OpenEndpoint(entry.DeviceId);
                if (endpoint is null || endpoint.Muted || !IsOurVolume(endpoint.Volume, entry))
                {
                    continue; // unplugged or changed by the user; RestoreNow settles it
                }

                WriteVolume(endpoint, entry, float.Lerp(entry.AppliedVolume, entry.PriorVolume, (float)progress));
            }
            catch (COMException)
            {
                // The device is going away; RestoreNow reports and retries.
            }
        }

        return false;
    }

    /// <summary>Undoes everything that can be undone now and keeps the rest in the journal.</summary>
    public void RestoreNow()
    {
        _active = null;
        _deferred = null;
        if (_recovery.Pending)
        {
            Recover(_recovery.Owner);
            return;
        }

        Restore(_ => true);
    }

    private void Restore(Predicate<MuteEntry> filter)
    {
        if (_entries.Count == 0 && !_journalDirty)
        {
            return;
        }

        var removed = _entries.RemoveAll(entry =>
        {
            try
            {
                return filter(entry) && TryUndo(entry);
            }
            catch (Exception e)
            {
                if (!entry.UndoFailureLogged)
                {
                    entry.UndoFailureLogged = true;
                    _logger.LogError(e, "An audio change could not be undone yet; trying again");
                }

                return false;
            }
        });

        if (removed > 0 || _journalDirty)
        {
            SaveJournal();
        }
    }

    private void SaveJournal()
    {
        try
        {
            _journal.Write(_entries);
            _journalDirty = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The audio is already correct. A stale file could later undo the user's own mute, so keep trying.
            _logger.LogWarning(e, "The recovery journal could not be updated; trying again");
            _journalDirty = true;
        }
    }

    private bool TryUndo(MuteEntry entry)
    {
        if (entry.SessionInstanceId is not null)
        {
            return TryUndoSession(entry);
        }

        using var endpoint = _outputs.OpenEndpoint(entry.DeviceId);
        if (endpoint is null)
        {
            return false;
        }

        if (entry.Fading || !entry.AppliedMute)
        {
            var current = endpoint.Volume;

            // Without a confirmed write the device may still be about to apply ours, so write the old value again.
            if (IsOurVolume(current, entry)
                || (entry.LastWritten is null && Math.Abs(current - entry.PriorVolume) <= ToleranceOf(entry)))
            {
                endpoint.Volume = entry.PriorVolume;
            }
        }

        // Written even if it reads "not muted": a slow device may not have reported our mute yet.
        if (entry.AppliedMute && !(entry.Fading && entry.Unmuted))
        {
            endpoint.Muted = entry.PriorMute;
        }

        return true;
    }

    private bool TryUndoSession(MuteEntry entry)
    {
        var sessions = _outputs.OpenSessions(entry.DeviceId);
        try
        {
            var match = sessions.FirstOrDefault(s => s.InstanceId == entry.SessionInstanceId)
                ?? (string.IsNullOrEmpty(entry.SessionPersistentId)
                    ? null
                    : sessions.FirstOrDefault(s => s.PersistentId == entry.SessionPersistentId));
            if (match is null)
            {
                return false; // Windows may remember the mute; undo it when the application returns
            }

            if (!entry.AppliedMute)
            {
                // A level we did not set is the user's; a mute they added stays in any case.
                if (IsOurVolume(match.Volume, entry))
                {
                    match.Volume = entry.PriorVolume;
                }
            }
            else if (match.Muted || !entry.Confirmed)
            {
                match.Muted = entry.PriorMute;
            }

            UndoInherited(entry, match, sessions);
            return true;
        }
        finally
        {
            DisposeAll(sessions);
        }
    }

    private void PlanEndpoint(IAudioEndpoint endpoint, MuteOptions options, List<(MuteEntry Entry, Action Change)> apply)
    {
        if (_entries.Find(e => e.SessionInstanceId is null && e.DeviceId == endpoint.Id) is { } existing)
        {
            _seen.Add(endpoint.Id);
            if (existing.ApplyFailed)
            {
                apply.Add((existing, () =>
                {
                    if (existing.Fading)
                    {
                        Reapply(existing);
                    }
                    else
                    {
                        ApplyEndpoint(endpoint, existing);
                    }
                }
                ));
            }
            else if (existing.AppliedMute && !existing.Fading)
            {
                ReleaseIfUserUnmuted(existing, endpoint.Muted);
            }
            else if (!existing.AppliedMute && !existing.Fading)
            {
                if (IsOurVolume(endpoint.Volume, existing))
                {
                    existing.Confirmed = true;
                }
                else if (existing.Confirmed)
                {
                    _entries.Remove(existing); // the user changed the master volume
                    _released = true;
                }
            }

            return;
        }

        if (_seen.Contains(endpoint.Id))
        {
            return;
        }

        var volume = endpoint.Volume;
        var muted = endpoint.Muted;
        _seen.Add(endpoint.Id);
        if (muted)
        {
            return; // muted by the user, nothing to do and nothing to undo
        }

        // Volume 0 would lose the left/right balance on some drivers, so 0% uses the mute flag.
        var mute = options.Mode == MuteMode.CompleteSilence || options.DuckPercent == 0;
        var target = mute ? volume : Math.Min(volume, options.DuckPercent / 100f);
        if (!mute && volume - target <= Tolerance)
        {
            return; // already at or below the target level
        }
        var entry = new MuteEntry
        {
            DeviceId = endpoint.Id,
            PriorVolume = volume,
            AppliedMute = mute,
            AppliedVolume = target,
            Coarse = !endpoint.CanFade,
            CreatedUtc = DateTimeOffset.UtcNow,
        };
        _entries.Add(entry);
        apply.Add((entry, () => ApplyEndpoint(endpoint, entry)));
    }

    private static void ApplyEndpoint(IAudioEndpoint endpoint, MuteEntry entry)
    {
        if (entry.AppliedMute)
        {
            endpoint.Muted = true;
            entry.Confirmed = endpoint.Muted;
        }
        else
        {
            WriteVolume(endpoint, entry, entry.AppliedVolume);
        }
    }

    /// <summary>
    /// The user unmuted a target we had muted. It is theirs from now on, also if they mute it again.
    /// A device that has not reported our mute yet is left alone.
    /// </summary>
    /// <summary>
    /// Windows remembers mute and level per application, so a session opened while we held them starts with ours. One
    /// that was never looked at has no entry of its own.
    /// </summary>
    private void UndoInherited(MuteEntry entry, IAudioSession match, IReadOnlyList<IAudioSession> sessions)
    {
        if (string.IsNullOrEmpty(entry.SessionPersistentId))
        {
            return;
        }

        foreach (var session in sessions)
        {
            if (session == match || session.PersistentId != entry.SessionPersistentId || _seen.Contains(session.InstanceId))
            {
                continue;
            }

            if (!entry.AppliedMute)
            {
                if (IsOurVolume(session.Volume, entry))
                {
                    session.Volume = entry.PriorVolume;
                }
            }
            else if ((entry.Confirmed || _active is null) && session.Muted)
            {
                session.Muted = entry.PriorMute;
            }
        }
    }

    private void ReleaseIfUserUnmuted(MuteEntry entry, bool muted)
    {
        if (muted)
        {
            entry.Confirmed = true;
            entry.UnmutedSince = null;
        }
        else if (entry.Confirmed)
        {
            entry.UnmutedSince ??= Time.GetTimestamp();
            if (Time.GetElapsedTime(entry.UnmutedSince.Value) >= UnmuteSettleTime)
            {
                _entries.Remove(entry);
                _released = true;
            }
        }
    }

    /// <summary>
    /// Windows remembers a session mute per application. Once the user unmutes it, an entry of an ended process of
    /// the same application must not unmute the user's next mute.
    /// </summary>
    private void ForgetEndedSessions(MuteEntry released, IReadOnlyList<IAudioSession> alive)
    {
        if (string.IsNullOrEmpty(released.SessionPersistentId))
        {
            return;
        }

        _entries.RemoveAll(e => e.DeviceId == released.DeviceId
            && e.SessionPersistentId == released.SessionPersistentId
            && alive.All(s => s.InstanceId != e.SessionInstanceId));
    }

    private void PlanSession(
        IAudioSession session,
        string deviceId,
        MuteOptions options,
        IReadOnlyList<IAudioSession> alive,
        List<(MuteEntry Entry, Action Change)> apply)
    {
        if (_entries.Find(e => e.SessionInstanceId == session.InstanceId) is { } existing)
        {
            if (existing.ApplyFailed)
            {
                if (!existing.AppliedMute && !IsOurVolume(session.Volume, existing)
                    && Math.Abs(session.Volume - existing.PriorVolume) > Tolerance)
                {
                    _entries.Remove(existing); // the user chose another level before we could set ours
                    _released = true;
                    return;
                }

                apply.Add((existing, () => ApplySession(session, existing)));
                return;
            }

            if (existing.AppliedMute)
            {
                ReleaseIfUserUnmuted(existing, session.Muted);
            }
            else if (IsOurVolume(session.Volume, existing))
            {
                existing.Confirmed = true; // also a write that arrived late
            }
            else if (existing.Confirmed)
            {
                _entries.Remove(existing); // the user chose another level
                _released = true;
            }

            if (!_entries.Contains(existing))
            {
                ForgetEndedSessions(existing, alive);
            }

            return;
        }

        if (_seen.Contains(session.InstanceId)
            || ApplicationRules.Change(options.Rules, session.Application, options.Mode, options.DuckPercent) is not { } change)
        {
            return;
        }

        var entry = change.Mute ? PlanSessionMute(session, deviceId) : PlanSessionVolume(session, deviceId, change);
        _seen.Add(session.InstanceId); // only now: a session that could not be read is looked at again
        if (entry is not null)
        {
            _entries.Add(entry);
            apply.Add((entry, () => ApplySession(session, entry)));
        }
    }

    private MuteEntry? PlanSessionMute(IAudioSession session, string deviceId)
    {
        // A new process of an application we muted starts muted, because Windows remembers it per application.
        var inherited = _extending && session.Muted
            && !string.IsNullOrEmpty(session.PersistentId)
            && _entries.Exists(e => e.AppliedMute && e.DeviceId == deviceId && e.SessionPersistentId == session.PersistentId);
        return session.Muted && !inherited ? null : new MuteEntry
        {
            DeviceId = deviceId,
            SessionInstanceId = session.InstanceId,
            SessionPersistentId = session.PersistentId,
            AppliedMute = true,
            CreatedUtc = DateTimeOffset.UtcNow,
        };
    }

    private MuteEntry? PlanSessionVolume(IAudioSession session, string deviceId, SessionChange change)
    {
        if (session.Muted)
        {
            return null; // muted by the user, nothing to do and nothing to undo
        }

        // Windows stores the level per application: a new or a sibling session may already carry our lowered one.
        var current = session.Volume;
        var prior = string.IsNullOrEmpty(session.PersistentId)
            ? current
            : _entries.Find(e => !e.AppliedMute && e.DeviceId == deviceId && e.SessionPersistentId == session.PersistentId && IsOurVolume(current, e))
                ?.PriorVolume ?? current;
        var target = change.Relative ? prior * change.Percent / 100f : Math.Min(prior, change.Percent / 100f);
        return prior - target <= Tolerance ? null : new MuteEntry
        {
            DeviceId = deviceId,
            SessionInstanceId = session.InstanceId,
            SessionPersistentId = session.PersistentId,
            PriorVolume = prior,
            AppliedVolume = target,
            CreatedUtc = DateTimeOffset.UtcNow,
        };
    }

    private static void ApplySession(IAudioSession session, MuteEntry entry)
    {
        if (entry.AppliedMute)
        {
            session.Muted = true;
            entry.Confirmed = session.Muted;
        }
        else
        {
            session.Volume = entry.AppliedVolume;
            var read = session.Volume;

            // A slow application still reports the old level; remembering that would disown our own write.
            entry.LastWritten = Math.Abs(read - entry.AppliedVolume) <= ToleranceOf(entry) ? read : null;
            entry.Confirmed = entry.LastWritten is not null;
        }
    }

    private void StartFades()
    {
        var starts = new List<(IAudioEndpoint Endpoint, MuteEntry Entry)>();
        var snapshots = new List<(MuteEntry Entry, bool Fading, float PriorVolume, float AppliedVolume, float? LastWritten)>();
        try
        {
            foreach (var entry in _entries.Where(e => e.SessionInstanceId is null))
            {
                var endpoint = _outputs.OpenEndpoint(entry.DeviceId);
                if (endpoint is null)
                {
                    continue;
                }

                starts.Add((endpoint, entry));
                if (!endpoint.CanFade)
                {
                    continue;
                }

                var current = endpoint.Volume;
                if (entry.AppliedMute ? !endpoint.Muted : !IsOurVolume(current, entry))
                {
                    continue; // the user took over
                }

                snapshots.Add((entry, entry.Fading, entry.PriorVolume, entry.AppliedVolume, entry.LastWritten));
                if (entry.AppliedMute)
                {
                    // Possibly adjusted by the user while muted. A level an unfinished fade left behind is not theirs.
                    if (!(entry.Fading && IsOurVolume(current, entry)))
                    {
                        entry.PriorVolume = current;
                    }

                    entry.AppliedVolume = entry.PriorVolume * 0.05f;
                    entry.LastWritten = null;
                }

                entry.Fading = true;
            }

            starts.RemoveAll(s =>
            {
                if (!s.Entry.Fading)
                {
                    s.Endpoint.Dispose();
                }

                return !s.Entry.Fading;
            });
            if (starts.Count == 0)
            {
                return;
            }

            try
            {
                _journal.Write(_entries);
            }
            catch
            {
                foreach (var (entry, fading, prior, applied, written) in snapshots)
                {
                    entry.Fading = fading;
                    entry.PriorVolume = prior;
                    entry.AppliedVolume = applied;
                    entry.LastWritten = written;
                }

                throw;
            }
            foreach (var (endpoint, entry) in starts)
            {
                WriteVolume(endpoint, entry, entry.AppliedVolume);
                if (entry.AppliedMute)
                {
                    endpoint.Muted = false;
                    entry.Unmuted = true;
                }
            }
        }
        finally
        {
            DisposeAll(starts.Select(s => s.Endpoint));
        }
    }

    /// <summary>Speech resumed during a fade: silence at once, keeping the originally saved volume.</summary>
    private void ReapplyFading()
    {
        foreach (var entry in _entries.Where(e => e.Fading).ToList())
        {
            try
            {
                Reapply(entry);
            }
            catch (COMException e)
            {
                _logger.LogWarning("An output refused the change (0x{Code:X8}); trying again", e.HResult);
                entry.ApplyFailed = true; // still Fading: the original volume is not back yet
            }
        }
    }

    private void Reapply(MuteEntry entry)
    {
        using var endpoint = _outputs.OpenEndpoint(entry.DeviceId);
        if (endpoint is null)
        {
            return;
        }

        var ours = IsOurVolume(endpoint.Volume, entry);
        var muted = endpoint.Muted;
        if (muted && entry.AppliedMute && !entry.Unmuted)
        {
            // The fade never removed our mute, so only the volume needs attention.
            if (ours)
            {
                endpoint.Volume = entry.PriorVolume;
            }
            else
            {
                entry.PriorVolume = endpoint.Volume;
            }

            entry.LastWritten = null;
            entry.Fading = false;
            SaveJournal();
            return;
        }

        if (muted || !ours)
        {
            // Changed by the user: their state becomes the new starting point.
            if (ours)
            {
                endpoint.Volume = entry.PriorVolume;
            }

            _entries.Remove(entry);
            SaveJournal();
            return;
        }

        if (entry.AppliedMute)
        {
            entry.Unmuted = false; // before the call: it may take effect and still report a failure
            endpoint.Muted = true;
            entry.Confirmed = endpoint.Muted;
            endpoint.Volume = entry.PriorVolume;
            entry.LastWritten = null;
        }
        else
        {
            WriteVolume(endpoint, entry, entry.AppliedVolume);
        }

        entry.Fading = false;
        SaveJournal(); // otherwise a crash would treat a volume the user sets now as part of the fade
    }

    private static float ToleranceOf(MuteEntry entry) => entry.Coarse ? CoarseTolerance : Tolerance;

    private static bool IsOurVolume(float current, MuteEntry entry)
    {
        var tolerance = ToleranceOf(entry);
        return entry.LastWritten is { } written
            ? Math.Abs(current - written) <= tolerance
            : entry.Fading
                ? current >= entry.AppliedVolume - tolerance && current <= entry.PriorVolume + tolerance
                : Math.Abs(current - entry.AppliedVolume) <= tolerance;
    }

    private static void WriteVolume(IAudioEndpoint endpoint, MuteEntry entry, float volume)
    {
        endpoint.Volume = volume;
        var read = endpoint.Volume;

        // A slow device still reports the old level; remembering that would disown our own write.
        // A coarsely stepped non-Bluetooth device may round slightly beyond Tolerance toward our target.
        var nearTarget = Math.Abs(read - volume) <= ToleranceOf(entry)
            || (Math.Abs(read - volume) <= CoarseTolerance && Math.Abs(read - entry.PriorVolume) > Tolerance);
        entry.LastWritten = nearTarget ? read : null;
        if (entry.LastWritten is not null && !entry.AppliedMute && !entry.Fading)
        {
            entry.Confirmed = true;
        }
    }

    private static void DisposeAll(IEnumerable<IDisposable> items)
    {
        foreach (var item in items)
        {
            try
            {
                item.Dispose();
            }
            catch (Exception)
            {
                // Ensure remaining COM wrappers are still released.
            }
        }
    }
}
