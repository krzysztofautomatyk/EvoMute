using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace VoiceMute.Core;

/// <summary>One change VoiceMute made to the system, with what is needed to undo it.</summary>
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
            return null;
        }
    }

    public void Write(IReadOnlyList<MuteEntry> entries)
    {
        if (entries.Count == 0)
        {
            File.Delete(path);
            return;
        }

        var document = new JournalDocument(Environment.ProcessId, entries);
        AtomicFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(document, CoreJsonContext.Default.JournalDocument));
    }
}

public sealed record MuteOptions(string OutputDeviceId, MuteMode Mode, int DuckPercent, IReadOnlyList<string> Excluded)
{
    public static MuteOptions From(AppSettings s) =>
        new(s.OutputDeviceId, s.MuteMode, s.MutedVolumePercent, s.ExcludedApplications);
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

    private static readonly TimeSpan MaxEntryAge = TimeSpan.FromDays(30);

    private readonly IAudioOutputs _outputs;
    private readonly RecoveryJournal _journal;
    private readonly ILogger<VolumeController> _logger;
    private readonly List<MuteEntry> _entries = [];

    /// <summary>Targets already handled in this mute period, so that a user's unmute is not undone.</summary>
    private readonly HashSet<string> _seen = [];

    private MuteOptions? _active;
    private bool _journalDirty;

    /// <summary>False only for the first look at the sessions of a mute period.</summary>
    private bool _extending;
    private (bool Pending, int? Owner) _recovery;
    private long _fadeStart;
    private int _fadeMs;

    public VolumeController(IAudioOutputs outputs, RecoveryJournal journal, ILogger<VolumeController> logger)
    {
        _outputs = outputs;
        _journal = journal;
        _logger = logger;
    }

    /// <summary>Changes that could not be undone yet, e.g. because the device is unplugged.</summary>
    public bool HasPending => _entries.Count > 0 || _journalDirty || _recovery.Pending;

    /// <summary>False when the configured output is not connected, so that nothing can be muted.</summary>
    public bool HasTarget { get; private set; } = true;

    public bool IsActive => _active is not null;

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
        _entries.AddRange(document.Entries.Where(e => DateTimeOffset.UtcNow - e.CreatedUtc < MaxEntryAge));
        _logger.LogWarning("Recovering {Count} audio change(s) left by process {Pid}", _entries.Count, document.OwnerProcessId);
        RestoreNow();
    }

    public void Mute(MuteOptions options)
    {
        if (_recovery.Pending)
        {
            Recover(_recovery.Owner);
        }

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
        var sessions = new List<(IAudioSession Session, string DeviceId)>();
        try
        {
            var apply = new List<(MuteEntry Entry, Action Change)>();
            var known = _entries.Count;
            foreach (var endpoint in targets)
            {
                try
                {
                    if (options.Mode != MuteMode.ApplicationMuting)
                    {
                        PlanEndpoint(endpoint, options, apply);
                        continue;
                    }

                    foreach (var session in _outputs.OpenSessions(endpoint.Id))
                    {
                        sessions.Add((session, endpoint.Id));
                    }

                    foreach (var (session, _) in sessions.Where(s => s.DeviceId == endpoint.Id))
                    {
                        PlanSession(session, endpoint.Id, options, apply);
                    }
                }
                catch (COMException e)
                {
                    // One disappearing device or application must not disturb the others or the microphone.
                    _logger.LogWarning("An output could not be read (0x{Code:X8}); trying again", e.HResult);
                }
            }

            if (_entries.Count != known)
            {
                _journal.Write(_entries);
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
            _fadeStart = Stopwatch.GetTimestamp();
        }
        else
        {
            RestoreNow();
        }
    }

    public bool StepRestore()
    {
        var progress = Math.Min(1, Stopwatch.GetElapsedTime(_fadeStart).TotalMilliseconds / Math.Max(1, _fadeMs));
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

        if (removed == 0 && !_journalDirty)
        {
            return;
        }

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
            if (IsOurVolume(endpoint.Volume, entry))
            {
                endpoint.Volume = entry.PriorVolume;
            }
        }

        // Already unmuted means the user did it. Volume set while muted is kept as well.
        if (entry.AppliedMute && !(entry.Fading && entry.LastWritten is not null) && endpoint.Muted)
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
                ?? sessions.FirstOrDefault(s => s.PersistentId == entry.SessionPersistentId);
            if (match is null)
            {
                return false; // Windows may remember the mute; undo it when the application returns
            }

            if (match.Muted)
            {
                match.Muted = entry.PriorMute;
            }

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
                apply.Add((existing, () => ApplyEndpoint(endpoint, existing)));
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
        }
        else
        {
            WriteVolume(endpoint, entry, entry.AppliedVolume);
        }
    }

    private void PlanSession(IAudioSession session, string deviceId, MuteOptions options, List<(MuteEntry Entry, Action Change)> apply)
    {
        if (_entries.Find(e => e.SessionInstanceId == session.InstanceId) is { } existing)
        {
            if (existing.ApplyFailed)
            {
                apply.Add((existing, () => session.Muted = true));
            }

            return;
        }

        if (!_seen.Add(session.InstanceId)
            || options.Excluded.Contains(session.Application, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        // A new process of an application we muted starts muted, because Windows remembers it per application.
        var inherited = _extending && session.Muted && _entries.Exists(e => e.SessionPersistentId == session.PersistentId);
        if (session.Muted && !inherited)
        {
            return;
        }

        var entry = new MuteEntry
        {
            DeviceId = deviceId,
            SessionInstanceId = session.InstanceId,
            SessionPersistentId = session.PersistentId,
            AppliedMute = true,
            CreatedUtc = DateTimeOffset.UtcNow,
        };
        _entries.Add(entry);
        apply.Add((entry, () => session.Muted = true));
    }

    private void StartFades()
    {
        var starts = new List<(IAudioEndpoint Endpoint, MuteEntry Entry)>();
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

                if (entry.AppliedMute)
                {
                    entry.PriorVolume = current; // possibly adjusted by the user while muted
                    entry.AppliedVolume = current * 0.05f;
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

            _journal.Write(_entries);
            foreach (var (endpoint, entry) in starts)
            {
                WriteVolume(endpoint, entry, entry.AppliedVolume);
                if (entry.AppliedMute)
                {
                    endpoint.Muted = false;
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
                entry.ApplyFailed = true;
                entry.Fading = false;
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
        if (endpoint.Muted || !ours)
        {
            // Changed by the user: their state becomes the new starting point.
            if (ours)
            {
                endpoint.Volume = entry.PriorVolume;
            }

            _entries.Remove(entry);
            _journal.Write(_entries);
            return;
        }

        if (entry.AppliedMute)
        {
            endpoint.Muted = true;
            endpoint.Volume = entry.PriorVolume;
            entry.LastWritten = null;
        }
        else
        {
            WriteVolume(endpoint, entry, entry.AppliedVolume);
        }

        entry.Fading = false;
    }

    private static bool IsOurVolume(float current, MuteEntry entry)
    {
        var tolerance = entry.Coarse ? CoarseTolerance : Tolerance;
        return entry.LastWritten is { } written
            ? Math.Abs(current - written) <= tolerance
            : entry.Fading
                ? current >= entry.AppliedVolume - tolerance && current <= entry.PriorVolume + tolerance
                : Math.Abs(current - entry.AppliedVolume) <= tolerance;
    }

    private static void WriteVolume(IAudioEndpoint endpoint, MuteEntry entry, float volume)
    {
        endpoint.Volume = volume;
        entry.LastWritten = endpoint.Volume;
    }

    private static void DisposeAll(IEnumerable<IDisposable> items)
    {
        foreach (var item in items)
        {
            item.Dispose();
        }
    }
}
