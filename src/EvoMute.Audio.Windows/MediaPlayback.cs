using System.Text;
using EvoMute.Core;
using Microsoft.Extensions.Logging;
using Windows.Foundation;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace EvoMute.Audio.Windows;

/// <summary>
/// Pauses the players that report to Windows and starts again only those it paused itself.
/// Not thread-safe; owned by the coordinator's worker thread.
/// </summary>
/// <remarks>Never throws: a player that cannot be paused must not stop the muting.</remarks>
public sealed class MediaPlayback(string journalPath, ILogger<MediaPlayback> logger) : IMediaPlayback
{
    /// <summary>After a crash, older than this is not resumed: music that starts by itself would surprise.</summary>
    private static readonly TimeSpan MaxJournalAge = TimeSpan.FromMinutes(10);

    /// <summary>A player told to play reports "paused" for a moment longer.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private Manager? _manager;
    private string[] _resumed = [];
    private DateTime _resumedAt;

    public void Pause(Func<string, bool> include)
    {
        try
        {
            var journal = ReadJournal();
            var settling = DateTime.UtcNow - _resumedAt < SettleTime ? _resumed : [];
            var targets = Sessions()
                .Where(s => include(MediaApplications.Name(s.SourceAppUserModelId))
                    && (s.GetPlaybackInfo().PlaybackStatus == Status.Playing || settling.Contains(s.SourceAppUserModelId)))
                .ToList();
            if (targets.Count == 0)
            {
                return;
            }

            // Written before the players are touched, so a crash can be undone.
            AtomicFile.Write(journalPath, Encoding.UTF8.GetBytes(string.Join('\n', journal.Union(targets.Select(s => s.SourceAppUserModelId)))));
            var refused = new List<string>();
            foreach (var session in targets)
            {
                // One player that does not answer must not keep the others playing.
                try
                {
                    if (!Run(session.TryPauseAsync()))
                    {
                        refused.Add(session.SourceAppUserModelId);
                    }
                }
                catch (Exception e)
                {
                    logger.LogWarning(e, "A player could not be paused"); // it may still pause, so it stays listed
                }
            }

            // A player that said no was not paused here; if the user pauses it, it is not ours to start.
            if (refused.Count > 0)
            {
                var kept = journal.Union(targets.Select(s => s.SourceAppUserModelId)).Except(refused.Except(journal)).ToArray();
                if (kept.Length == 0)
                {
                    File.Delete(journalPath);
                }
                else
                {
                    AtomicFile.Write(journalPath, Encoding.UTF8.GetBytes(string.Join('\n', kept)));
                }
            }
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Playback could not be paused");
        }
    }

    public void Resume()
    {
        try
        {
            var journal = ReadJournal();
            if (journal.Length == 0)
            {
                return;
            }

            var failed = new List<string>();
            var resumed = new List<string>();

            foreach (var session in Sessions().Where(s => journal.Contains(s.SourceAppUserModelId)))
            {
                try
                {
                    // Only what is still paused: a player the user stopped or started again is left alone.
                    if (session.GetPlaybackInfo().PlaybackStatus == Status.Paused)
                    {
                        (Run(session.TryPlayAsync()) ? resumed : failed).Add(session.SourceAppUserModelId);
                    }
                }
                catch (Exception e)
                {
                    logger.LogWarning(e, "A player could not be resumed");
                    failed.Add(session.SourceAppUserModelId);
                }
            }

            _resumed = [.. resumed];
            _resumedAt = DateTime.UtcNow;
            if (failed.Count == 0)
            {
                File.Delete(journalPath);
                return;
            }

            // Only these are tried again, and no longer than the first pause allows.
            var written = File.GetLastWriteTimeUtc(journalPath);
            AtomicFile.Write(journalPath, Encoding.UTF8.GetBytes(string.Join('\n', failed)));
            File.SetLastWriteTimeUtc(journalPath, written);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Playback could not be resumed; the journal is kept for a later attempt");
        }
    }

    private string[] ReadJournal()
    {
        if (!File.Exists(journalPath))
        {
            return [];
        }

        if (DateTime.UtcNow - File.GetLastWriteTimeUtc(journalPath) > MaxJournalAge)
        {
            File.Delete(journalPath);
            return [];
        }

        return File.ReadAllLines(journalPath);
    }

    private IReadOnlyList<GlobalSystemMediaTransportControlsSession> Sessions()
    {
        _manager ??= Run(Manager.RequestAsync());
        return _manager.GetSessions();
    }

    private static T Run<T>(IAsyncOperation<T> operation)
    {
        var task = operation.AsTask();
        return task.Wait(Timeout) ? task.Result : throw new TimeoutException("Windows media controls did not answer");
    }
}
