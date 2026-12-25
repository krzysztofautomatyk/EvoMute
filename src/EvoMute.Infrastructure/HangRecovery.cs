using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

/// <summary>
/// A call into the audio system that never returns leaves the output muted, and the shortcut, the menu and the sleep
/// handler all wait on the same stuck thread. This restores from the journal on another thread, ends the process and
/// lets the watchdog start a new one.
/// </summary>
internal static class HangRecovery
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    /// <summary>20 seconds without a round: far longer than any call that opens a Bluetooth microphone takes.</summary>
    private const int Limit = 10;

    /// <summary>A second hang this soon is not cured by starting again.</summary>
    private static readonly TimeSpan RestartPause = TimeSpan.FromMinutes(10);

    /// <param name="watched">Whether a watchdog waits for this process to end.</param>
    public static IDisposable Watch(ApplicationCoordinator coordinator, Func<bool> watched, ILogger logger)
    {
        var monitor = new StallMonitor(() => coordinator.Heartbeat, Limit, () => Recover(watched(), logger));
        var busy = 0;
        return new System.Threading.Timer(
            _ =>
            {
                // A stopped coordinator is silent for good, e.g. while an open dialog still holds up the exit. One that hangs
                // while it stops is ended by EndStuck, which does not start the program again.
                if (!Debugger.IsAttached && !coordinator.HasStopped && !coordinator.IsStuck && Interlocked.Exchange(ref busy, 1) == 0)
                {
                    monitor.Check();
                    Interlocked.Exchange(ref busy, 0);
                }
            },
            null, CheckInterval, CheckInterval);
    }

    /// <summary>The user left while the audio thread hangs: the watchdog restores, and nothing starts again.</summary>
    public static void EndStuck(bool watched, ILogger logger)
    {
        logger.LogCritical("The audio thread did not stop; ending the process so that the audio can be restored");
        if (!watched)
        {
            RestoreNow(logger);
        }

        using var self = Process.GetCurrentProcess();
        self.Kill();
    }

    private static void Recover(bool watched, ILogger logger)
    {
        logger.LogCritical("The audio thread has not answered for {Seconds} s; ending the process to restore the audio",
            (CheckInterval * Limit).TotalSeconds);
        if (!watched)
        {
            RestoreNow(logger);
        }

        // With a watchdog the journal stays for the next process: a call that is still on its way to the audio service
        // may arrive after a restore made from here.
        try
        {
            RequestRestart(AppPaths.DataDirectory, Environment.ProcessId);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "A restart could not be requested");
        }

        // Not Environment.Exit: finalizers would touch the objects the stuck thread holds.
        using var self = Process.GetCurrentProcess();
        self.Kill();
    }

    private static void RestoreNow(ILogger logger)
    {
        var restore = new Thread(() =>
        {
            try
            {
                Watchdog.RestoreFromJournal(Environment.ProcessId);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Audio could not be restored; the journal is kept for the next process");
            }
        })
        { IsBackground = true, Name = "EvoMute hang recovery" };
        restore.Start();
        restore.Join(TimeSpan.FromSeconds(10)); // the audio service itself may be the thing that hangs
    }

    public static void RequestRestart(string directory, int processId) =>
        File.WriteAllText(RequestFile(directory), processId.ToString(CultureInfo.InvariantCulture));

    /// <summary>True once, when this process asked to be replaced and no replacement happened just before.</summary>
    public static bool TakeRestartRequest(string directory, int processId)
    {
        try
        {
            var request = RequestFile(directory);
            if (!File.Exists(request))
            {
                return false;
            }

            var asked = File.ReadAllText(request).Trim() == processId.ToString(CultureInfo.InvariantCulture);
            File.Delete(request);
            var last = Path.Combine(directory, "restart.last");
            if (!asked || (File.Exists(last) && DateTime.UtcNow - File.GetLastWriteTimeUtc(last) < RestartPause))
            {
                return false;
            }

            File.WriteAllText(last, "");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string RequestFile(string directory) => Path.Combine(directory, "restart.request");

    /// <returns>False when nothing was started; the caller looks after the audio then.</returns>
    public static bool Restart()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [StartupManager.MinimizedArgument])
            {
                UseShellExecute = false,
            });
            return process is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
