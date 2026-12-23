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
            foreach (var session in targets)
            {
                Run(session.TryPauseAsync());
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

            // Only what is still paused: a player the user stopped or started again is left alone.
            foreach (var session in Sessions().Where(s =>
                journal.Contains(s.SourceAppUserModelId) && s.GetPlaybackInfo().PlaybackStatus == Status.Paused))
            {
                Run(session.TryPlayAsync());
            }

            _resumed = journal;
            _resumedAt = DateTime.UtcNow;
            File.Delete(journalPath);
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
