using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.App;
using EvoMute.Audio.Windows;
using EvoMute.Core;
using EvoMute.Vad;

namespace EvoMute.Infrastructure;

/// <summary>What a user interface adds to the application.</summary>
public interface IUserInterface
{
    /// <summary>A message before anything else exists.</summary>
    void Warn(string message);

    void Register(IServiceCollection services);

    /// <summary>The first thing the one running instance does. True ends the process.</summary>
    bool Starting() => false;

    /// <summary>Starts the coordinator, runs the message loop and returns after the user exits.</summary>
    void Run(IServiceProvider services, SingleInstance instance, bool showSettings);
}

/// <summary>Start and end of the process, the same for every user interface.</summary>
public static class AppHost
{
    public static int Run(string[] args, IUserInterface ui)
    {
        switch (args.FirstOrDefault())
        {
            case Watchdog.Argument:
                return args.Length == 2 && int.TryParse(args[1], out var pid) && pid > 0 && pid != Environment.ProcessId
                    ? Watchdog.Run(pid)
                    : 2;
            case "--restore":
                return Watchdog.RestoreFromJournal(ownerProcessId: null) ? 0 : 1;
            case "--exit":
                return SingleInstance.RequestExit(TimeSpan.FromSeconds(10)) ? 0 : 1;
        }

        using var instance = new SingleInstance();
        if (!instance.IsFirst)
        {
            if (!args.Contains(StartupManager.MinimizedArgument))
            {
                SingleInstance.RequestSettings();
            }

            return 0;
        }

        // Before anything that could fail: what a process that died left muted comes back first.
        RestoreLeftovers();

        if (ui.Starting())
        {
            return 0;
        }

        // Two programs muting the same output would undo each other's work.
        if (AppPaths.LegacyDataDirectory is not null && SingleInstance.IsLegacyRunning())
        {
            Strings.Use(new AppSettings().Language);
            Watchdog.RestoreFromJournal(ownerProcessId: null); // a waiting watchdog has just left this to us
            ui.Warn(Strings.Get("LegacyRunning"));
            return 1;
        }

        MigrateFromVoiceMute();
        RunApplication(instance, args, ui);
        return 0;
    }

    /// <summary>
    /// On a thread of its own: a hung audio service must not keep the program, which was perhaps started to recover from
    /// exactly that, from reaching its watchdog. The coordinator tries again, and says so if it cannot.
    /// </summary>
    private static void RestoreLeftovers()
    {
        var restore = new Thread(() =>
        {
            try
            {
                Watchdog.RestoreFromJournal(ownerProcessId: null);
            }
            catch (Exception e)
            {
                try
                {
                    using var logging = new FileLoggerProvider(AppPaths.Logs);
                    logging.CreateLogger("EvoMute").LogError(e, "The audio left behind could not be restored yet");
                }
                catch
                {
                    // Logging failure must never crash the recovery thread.
                }
            }
        })
        { IsBackground = true, Name = "EvoMute start recovery" };
        restore.Start();
        restore.Join(TimeSpan.FromSeconds(10));
    }

    private static void MigrateFromVoiceMute()
    {
        if (AppPaths.LegacyDataDirectory is not { } legacy)
        {
            return;
        }

        using var logging = new FileLoggerProvider(AppPaths.Logs);
        if (LegacyMigration.Run(legacy, AppPaths.DataDirectory, logging.CreateLogger("Migration")))
        {
            // The old program must not start next to this one at the next sign-in.
            StartupManager.RemoveLegacyEntry(logging.CreateLogger("Migration"));
        }
    }

    private static void RunApplication(SingleInstance instance, string[] args, IUserInterface ui)
    {
        var collection = CoreServices();
        ui.Register(collection);
        using var services = collection.BuildServiceProvider();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("EvoMute");
        logger.LogInformation("Starting: {System}", DiagnosticReport.SystemSummary());

        using var watchdog = new Watchdog(services.GetRequiredService<ILogger<Watchdog>>());
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try
            {
                logger.LogCritical(e.ExceptionObject as Exception, "Fatal error; restoring audio");
            }
            catch
            {
                // Logging must never block recovery.
            }

            if (watchdog.IsRunning)
            {
                return; // let the watchdog restore cleanly after process exit
            }

            var restore = new Thread(() =>
            {
                try
                {
                    Watchdog.RestoreFromJournal(Environment.ProcessId, TimeSpan.FromSeconds(3));
                }
                catch
                {
                    // Journal stays for next start.
                }
            })
            { IsBackground = true, Name = "EvoMute crash recovery" };
            restore.Start();
            restore.Join(TimeSpan.FromSeconds(5));
        };

        var settings = services.GetRequiredService<SettingsService>();
        foreach (var problem in Strings.Load(Strings.UserFolder))
        {
            logger.LogWarning("Language file {Problem}", problem);
        }

        Strings.Use(settings.Current.Language);
        logger.LogInformation("{Settings}; excluded: {Excluded}; call programs: {Calls}",
            settings.Current, string.Join(", ", settings.Current.ExcludedApplications), string.Join(", ", settings.Current.CallApplications));
        try
        {
            var devices = services.GetRequiredService<IAudioDeviceManager>();
            logger.LogInformation(
                "Microphones: {Microphones}; outputs: {Outputs}",
                string.Join(", ", devices.GetMicrophones()), string.Join(", ", devices.GetOutputs()));
        }
        catch (Exception e)
        {
            // Only for the log: a device that is just connecting must not stop the start.
            logger.LogWarning(e, "The audio devices could not be listed");
        }

        watchdog.Start();

        var showSettings = settings.IsFirstRun || args.Contains("--settings")
            || (!settings.Current.StartMinimized && !args.Contains(StartupManager.MinimizedArgument));
        if (!LegacyMigration.IsPending(AppPaths.LegacyDataDirectory, AppPaths.DataDirectory))
        {
            settings.RecordFirstRun();
        }

        using (HangRecovery.Watch(services.GetRequiredService<ApplicationCoordinator>(), () => watchdog.IsRunning, logger))
        {
            ui.Run(services, instance, showSettings);
        }

        var coordinator = services.GetRequiredService<ApplicationCoordinator>();
        coordinator.Dispose();
        if (coordinator.IsStuck)
        {
            // Releasing the services would wait for the same call for ever: no end, so no watchdog, and no new start either.
            HangRecovery.EndStuck(watchdog.IsRunning, logger);
        }

        logger.LogInformation("Stopped");
    }

    private static IServiceCollection CoreServices() => new ServiceCollection()
        .AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(new FileLoggerProvider(AppPaths.Logs)))
        .AddSingleton(p => new SettingsService(AppPaths.Settings, p.GetRequiredService<ILogger<SettingsService>>()))
        .AddSingleton(p => new RecoveryJournal(AppPaths.Journal, p.GetRequiredService<ILogger<RecoveryJournal>>()))
        .AddSingleton<AudioSessionManager>()
        .AddSingleton<IAudioOutputs>(p => p.GetRequiredService<AudioSessionManager>())
        .AddSingleton<IAudioDeviceManager>(_ => new AudioDeviceManager(Path.Combine(AppPaths.DataDirectory, "headsets.txt")))
        .AddSingleton<IAudioCapture, AudioCaptureService>()
        .AddSingleton<IVoiceActivityDetector, SileroVoiceActivityDetector>()
        .AddSingleton<VolumeController>()
        .AddSingleton<IRunningApplications, RunningApplications>()
        .AddSingleton<IMediaPlayback>(p => new MediaPlayback(AppPaths.MediaJournal, p.GetRequiredService<ILogger<MediaPlayback>>()))
        .AddSingleton<ApplicationCoordinator>()
        .AddSingleton<IEvoMuteController, CoordinatorController>()
        .AddSingleton<StartupManager>()
        .AddSingleton<IStartupRegistration, StartupRegistration>();
}

/// <summary>
/// A second copy of this executable that only waits for the main process to end. If the main
/// process dies without cleaning up, the journal still exists and the watchdog undoes it.
/// </summary>
internal sealed class Watchdog(ILogger<Watchdog> logger) : IDisposable
{
    public const string Argument = "--watchdog";
    private const int MaxRestarts = 5;

    private readonly Lock _gate = new();
    private Process? _process;
    private int _restarts;
    private bool _disposed;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                try
                {
                    return !_disposed && _process is { HasExited: false };
                }
                catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
                {
                    return false;
                }
            }
        }
    }

    public static int Run(int processId)
    {
        using var running = SingleInstance.MarkWatchdogRunning();
        using var exit = SingleInstance.ExitRequests();
        try
        {
            using var main = Process.GetProcessById(processId);
            main.WaitForExit();
        }
        catch (ArgumentException)
        {
            // Already gone.
        }

        // The new process restores the journal first thing and has a watchdog of its own.
        if (HangRecovery.TakeRestartRequest(AppPaths.DataDirectory, processId) && HangRecovery.Restart())
        {
            return 0;
        }

        var exitedByRequest = false;
        using var outputs = new AudioSessionManager();
        Controller(outputs).RecoverUntilDone(
            processId,
            delay =>
            {
                if (exit.WaitOne(delay))
                {
                    exitedByRequest = true;
                    return true;
                }

                return false;
            },
            attempt => SingleInstance.HoldRecovery(() =>
            {
                // A new instance takes the journal over, and has a watchdog of its own.
                if (SingleInstance.IsRunning())
                {
                    return false;
                }

                attempt();
                return true;
            }));
        if (!exitedByRequest)
        {
            SingleInstance.HoldRecovery(() =>
            {
                if (!SingleInstance.IsRunning())
                {
                    ResumeMedia();
                }

                return true;
            });
        }

        return 0;
    }

    /// <summary>Works without any state of the main process, so it is also safe while that process is failing.</summary>
    /// <returns>False when another process kept the recovery lock for too long; nothing was changed then.</returns>
    public static bool RestoreFromJournal(int? ownerProcessId, TimeSpan? patience = null)
    {
        var ran = false;
        SingleInstance.HoldRecovery(() =>
        {
            ran = true;
            using var outputs = new AudioSessionManager();
            Controller(outputs).Recover(ownerProcessId);
            ResumeMedia();
            return true;
        }, patience);
        return ran;
    }

    private static void ResumeMedia() => new MediaPlayback(AppPaths.MediaJournal, NullLogger<MediaPlayback>.Instance).Resume();

    private static VolumeController Controller(AudioSessionManager outputs) => new(
        outputs, new RecoveryJournal(AppPaths.Journal, NullLogger<RecoveryJournal>.Instance), NullLogger<VolumeController>.Instance);

    public void Start()
    {
        if (string.IsNullOrEmpty(Environment.ProcessPath))
        {
            logger.LogError("Watchdog could not be started: process path is unknown");
            return;
        }

        Process? previous;
        try
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(Environment.ProcessPath, [Argument, Environment.ProcessId.ToString()])
                {
                    UseShellExecute = false,
                },
                EnableRaisingEvents = true,
            };
            process.Exited += (_, _) => Restart();
            lock (_gate)
            {
                if (_disposed)
                {
                    process.Dispose();
                    return;
                }

                previous = _process;
                _process = process;
                process.Start();
            }

            previous?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogError(e, "Watchdog could not be started; recovery works at the next start only");
        }
    }

    public void Dispose()
    {
        // The watchdog ends by itself right after this process.
        Process? process;
        lock (_gate)
        {
            _disposed = true;
            process = _process;
            _process = null;
        }

        process?.Dispose();
    }

    private void Restart()
    {
        int delayMs;
        lock (_gate)
        {
            if (_disposed || ++_restarts > MaxRestarts)
            {
                return;
            }

            delayMs = Math.Min(1000, 200 * _restarts);
        }

        logger.LogWarning("Watchdog ended unexpectedly; starting it again");
        Thread.Sleep(delayMs);
        Start();
    }
}

/// <summary>One instance per user session, with a small signal channel for later instances.</summary>
public sealed class SingleInstance : IDisposable
{
    private static readonly string Prefix = $@"Local\{AppPaths.InstanceName}.";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show = new(false, EventResetMode.AutoReset, Prefix + "ShowSettings");
    private readonly EventWaitHandle _exit = new(false, EventResetMode.AutoReset, Prefix + "Exit");
    private RegisteredWaitHandle? _showWait;
    private RegisteredWaitHandle? _exitWait;

    public SingleInstance()
    {
        _mutex = new Mutex(true, Prefix + "Instance", out IsFirst);
        if (IsFirst)
        {
            // Lets a watchdog that is just changing the audio finish; it starts nothing after this.
            HoldRecovery(static () => true);
        }
    }

    public static bool IsRunning() => Exists("Instance");

    /// <summary>Signalled when an installer or "--exit" asks every process of this application to end.</summary>
    public static EventWaitHandle ExitRequests() => new(false, EventResetMode.AutoReset, Prefix + "Exit");

    /// <summary>Only one process at a time takes over or changes what another one left behind.</summary>
    /// <returns>
    /// What the work returned. True also when another process kept the lock for too long: nothing was run, ask again.
    /// </returns>
    public static bool HoldRecovery(Func<bool> work, TimeSpan? patience = null)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(false, Prefix + "Recovery");
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }

        using (mutex)
        {
            bool owned;
            try
            {
                owned = mutex.WaitOne(patience ?? TimeSpan.FromSeconds(10));
            }
            catch (AbandonedMutexException)
            {
                owned = true;
            }

            if (!owned)
            {
                return true;
            }

            try
            {
                return work();
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
    }

    public readonly bool IsFirst;

    public static void RequestSettings() => Signal("ShowSettings");

    public static bool IsLegacyRunning()
    {
        var exists = Mutex.TryOpenExisting(@"Local\VoiceMute.Instance", out var mutex);
        mutex?.Dispose();
        return exists;
    }

    public static IDisposable MarkWatchdogRunning() => new Mutex(false, Prefix + "Watchdog");

    /// <summary>Returns true once neither the application nor its watchdog is running, so files can be replaced.</summary>
    public static bool RequestExit(TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (Exists("Instance") || Exists("Watchdog"))
        {
            Signal("Exit"); // repeated: a watchdog starts to listen only after the application has gone

            if (watch.Elapsed > timeout)
            {
                return false;
            }

            Thread.Sleep(100);
        }

        return true;
    }

    public void Listen(Action showSettings, Action exit)
    {
        _showWait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => showSettings(), null, Timeout.Infinite, false);
        _exitWait = ThreadPool.RegisterWaitForSingleObject(_exit, (_, _) => exit(), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _showWait?.Unregister(null);
        _exitWait?.Unregister(null);
        if (IsFirst)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Disposed from a thread other than the creator.
            }
        }

        _mutex.Dispose();
        _show.Dispose();
        _exit.Dispose();
    }

    private static bool Exists(string name)
    {
        try
        {
            var exists = Mutex.TryOpenExisting(Prefix + name, out var mutex);
            mutex?.Dispose();
            return exists;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void Signal(string name)
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(Prefix + name, out var handle))
            {
                using (handle)
                {
                    handle.Set();
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            // Cannot signal an elevated instance.
        }
    }
}
