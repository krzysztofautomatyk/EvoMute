using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.Audio.Windows;
using EvoMute.Core;
using EvoMute.Vad;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("EvoMute.UnitTests")]

namespace EvoMute.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case Watchdog.Argument when args.Length == 2 && int.TryParse(args[1], out var pid):
                return Watchdog.Run(pid);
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

        // Two programs muting the same output would undo each other's work.
        if (AppPaths.LegacyDataDirectory is not null && SingleInstance.IsLegacyRunning())
        {
            Strings.Use(new AppSettings().Language);
            Watchdog.RestoreFromJournal(ownerProcessId: null); // a waiting watchdog has just left this to us
            MessageBox.Show(Strings.Get("LegacyRunning"), "EvoMute", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }

        MigrateFromVoiceMute();
        RunApplication(instance, args);
        return 0;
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

    private static void RunApplication(SingleInstance instance, string[] args)
    {
        using var services = ConfigureServices();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("EvoMute");
        logger.LogInformation("Starting: {System}", DiagnosticReport.SystemSummary());

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => logger.LogError(e.Exception, "Unhandled UI exception");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            logger.LogCritical(e.ExceptionObject as Exception, "Fatal error; restoring audio");
            Watchdog.RestoreFromJournal(Environment.ProcessId);
        };

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);

        var settings = services.GetRequiredService<SettingsService>();
        foreach (var problem in Strings.Load(Strings.UserFolder))
        {
            logger.LogWarning("Language file {Problem}", problem);
        }

        Strings.Use(settings.Current.Language);
        logger.LogInformation("{Settings}; excluded: {Excluded}; call programs: {Calls}",
            settings.Current, string.Join(", ", settings.Current.ExcludedApplications), string.Join(", ", settings.Current.CallApplications));
        var devices = services.GetRequiredService<IAudioDeviceManager>();
        logger.LogInformation(
            "Microphones: {Microphones}; outputs: {Outputs}",
            string.Join(", ", devices.GetMicrophones()), string.Join(", ", devices.GetOutputs()));

        using var watchdog = new Watchdog(services.GetRequiredService<ILogger<Watchdog>>());
        watchdog.Start();

        using var context = services.GetRequiredService<TrayIconController>();
        instance.Listen(context.ShowSettingsFromAnyThread, context.ExitFromAnyThread);
        services.GetRequiredService<ApplicationCoordinator>().Start();
        if (!LegacyMigration.IsPending(AppPaths.LegacyDataDirectory, AppPaths.DataDirectory))
        {
            settings.RecordFirstRun();
        }

        if (settings.IsFirstRun || args.Contains("--settings")
            || (!settings.Current.StartMinimized && !args.Contains(StartupManager.MinimizedArgument)))
        {
            context.ShowSettings();
        }

        Application.Run(context);
        services.GetRequiredService<ApplicationCoordinator>().Dispose();
        logger.LogInformation("Stopped");
    }

    private static ServiceProvider ConfigureServices() => new ServiceCollection()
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
        .AddSingleton<StartupManager>()
        .AddSingleton<TrayIconController>()
        .BuildServiceProvider();
}

/// <summary>
/// A second copy of this executable that only waits for the main process to end. If the main
/// process dies without cleaning up, the journal still exists and the watchdog undoes it.
/// </summary>
internal sealed class Watchdog(ILogger<Watchdog> logger) : IDisposable
{
    public const string Argument = "--watchdog";
    private const int MaxRestarts = 5;

    private Process? _process;
    private int _restarts;
    private volatile bool _disposed;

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

        using var outputs = new AudioSessionManager();
        Controller(outputs).RecoverUntilDone(processId, exit.WaitOne, attempt => SingleInstance.HoldRecovery(() =>
        {
            // A new instance takes the journal over, and has a watchdog of its own.
            if (SingleInstance.IsRunning())
            {
                return false;
            }

            attempt();
            return true;
        }));
        SingleInstance.HoldRecovery(() =>
        {
            if (!SingleInstance.IsRunning())
            {
                ResumeMedia();
            }

            return true;
        });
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
        try
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(Environment.ProcessPath!, [Argument, Environment.ProcessId.ToString()])
                {
                    UseShellExecute = false,
                },
                EnableRaisingEvents = true,
            };
            process.Exited += (_, _) => Restart();
            process.Start();
            _process = process;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogError(e, "Watchdog could not be started; recovery works at the next start only");
        }
    }

    public void Dispose()
    {
        // The watchdog ends by itself right after this process.
        _disposed = true;
        _process?.Dispose();
    }

    private void Restart()
    {
        if (_disposed || ++_restarts > MaxRestarts)
        {
            return;
        }

        logger.LogWarning("Watchdog ended unexpectedly; starting it again");
        Start();
    }
}

/// <summary>One instance per user session, with a small signal channel for later instances.</summary>
internal sealed class SingleInstance : IDisposable
{
    private static readonly string Prefix = $@"Local\{AppPaths.InstanceName}.";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show = new(false, EventResetMode.AutoReset, Prefix + "ShowSettings");
    private readonly EventWaitHandle _exit = new(false, EventResetMode.AutoReset, Prefix + "Exit");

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
        using var mutex = new Mutex(false, Prefix + "Recovery");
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
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => showSettings(), null, Timeout.Infinite, false);
        ThreadPool.RegisterWaitForSingleObject(_exit, (_, _) => exit(), null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        _mutex.Dispose();
        _show.Dispose();
        _exit.Dispose();
    }

    private static bool Exists(string name)
    {
        var exists = Mutex.TryOpenExisting(Prefix + name, out var mutex);
        mutex?.Dispose();
        return exists;
    }

    private static void Signal(string name)
    {
        if (EventWaitHandle.TryOpenExisting(Prefix + name, out var handle))
        {
            handle.Set();
            handle.Dispose();
        }
    }
}
