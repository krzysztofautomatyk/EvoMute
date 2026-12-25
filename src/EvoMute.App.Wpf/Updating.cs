using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Locators;
using EvoMute.App;
using EvoMute.Core;
using EvoMute.Infrastructure;
using EvoMute.Updates;
using EvoMute.Updates.VelopackAdapter;
using EvoMute.Desktop.ViewModels;

namespace EvoMute.Desktop;

/// <summary>Connects the installer and the update logic with the application.</summary>
internal static class Updating
{
    private const string PackageId = "EvoMuteApp";

    private static string? _testFeed;

    /// <summary>Must be the first thing the program does: the installer runs it for its hooks.</summary>
    public static void RunInstallerHooks()
    {
        VelopackApp.Build()
            // Never on its own: an installation may only start after audio is restored.
            .SetAutoApplyOnStartup(false)
            .OnBeforeUpdateFastCallback(_ =>
            {
                IsolateTestInstallation();
                Installation.StopRunningCopy();
            })
            .OnBeforeUninstallFastCallback(_ =>
            {
                IsolateTestInstallation();
                Installation.Remove();
            })
            .Run();

        // Only Run knows where the program is installed.
        IsolateTestInstallation();
    }

    internal const string SettingsBeforeUpdate = "settings.before-update.json";

    // A package built under another name must never touch the settings, the journal or the autostart of the real one.
    private static void IsolateTestInstallation()
    {
        if (VelopackLocator.Current is not { CurrentlyInstalledVersion: not null, AppId: { } id } || id == PackageId)
        {
            return;
        }

        Environment.SetEnvironmentVariable("EVOMUTE_INSTANCE", id);
        Environment.SetEnvironmentVariable(
            "EVOMUTE_DATA_DIR",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), id + ".Data"));
        _testFeed = Environment.GetEnvironmentVariable("EVOMUTE_UPDATE_FEED");
    }

    /// <summary>The health check after an update; needs nothing but the update record.</summary>
    public static StartAction CheckStart() => WithLogger(logger => UpdateStartup.OnStart(Store(logger), Backend().CurrentVersion));

    /// <returns>True when the previous version is being installed and this process has to end.</returns>
    public static bool TryRollBack() => WithLogger(logger =>
    {
        logger.LogError("Version {Version} did not start properly; going back", Backend().CurrentVersion);
        Watchdog.RestoreFromJournal(ownerProcessId: null);
        try
        {
            // The new version may have rewritten the settings in a form the old one does not understand.
            var before = Path.Combine(AppPaths.DataDirectory, SettingsBeforeUpdate);
            if (File.Exists(before))
            {
                AtomicFile.Write(AppPaths.Settings, File.ReadAllBytes(before));
            }

            Backend().RollBackAfterExit();
            return true;
        }
        catch (Exception e)
        {
            logger.LogError(e, "The previous version could not be restored");
            return false;
        }
    });

    public static void RestartAfterFailedStart(string[] args, Exception error) => WithLogger(logger =>
    {
        logger.LogCritical(error, "The new version failed; restoring audio and starting it again");
        Watchdog.RestoreFromJournal(Environment.ProcessId);
        if (!string.IsNullOrEmpty(Environment.ProcessPath))
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath, args) { UseShellExecute = false })?.Dispose();
        }

        return true;
    });

    private static T WithLogger<T>(Func<ILogger, T> work)
    {
        using var logging = new FileLoggerProvider(AppPaths.Logs);
        return work(logging.CreateLogger("Updates"));
    }

    private static UpdateStore Store(ILogger logger) => new(Path.Combine(AppPaths.DataDirectory, "update.json"), logger);

    private static VelopackBackend Backend() =>
        // A test feed comes from the person testing, not from the publisher.
        new(new UpdateLocations(Repository, _testFeed, _testFeed is null ? PublicKey : ""),
            Path.Combine(AppPaths.DataDirectory, "rollback"));

    public static IServiceCollection AddUpdates(this IServiceCollection services) => services
        .AddSingleton(p => Store(p.GetRequiredService<ILoggerFactory>().CreateLogger("Updates")))
        .AddSingleton<IUpdateBackend>(_ => Backend())
        .AddSingleton<UpdateHost>()
        .AddSingleton<IUpdateHost>(p => p.GetRequiredService<UpdateHost>())
        .AddSingleton(p => new UpdateCoordinator(
            p.GetRequiredService<IUpdateBackend>(),
            p.GetRequiredService<IUpdateHost>(),
            p.GetRequiredService<UpdateStore>(),
            () =>
            {
                var s = p.GetRequiredService<SettingsService>().Current;
                return new UpdatePreferences(s.UpdateMode, s.UpdateChannel);
            },
            p.GetRequiredService<ILoggerFactory>().CreateLogger("Updates")));

    /// <summary>This build refuses releases without the signature of the publisher.</summary>
    public static bool ChecksPublisher => _testFeed is null && PublicKey.Length > 0;

    // Set at build time once there is a public repository: -p:EvoMuteUpdateRepository=...
    private static string Repository => Metadata("UpdateRepository");

    private static string PublicKey => Metadata("UpdatePublicKey");

    private static string Metadata(string key) => typeof(Updating).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == key)?.Value ?? "";
}

internal sealed class UpdateHost(ApplicationCoordinator coordinator, IUiDispatcher ui, ILogger<UpdateHost> logger) : IUpdateHost
{
    /// <summary>Ends the application the ordinary way; set by the message loop.</summary>
    public Action Shutdown { get; set; } = () => { };

    public bool IsIdle => coordinator.Status is { State: EvoMuteState.Standby or EvoMuteState.Disabled, InCall: false };

    public Task<bool> PrepareAsync()
    {
        try
        {
            if (File.Exists(AppPaths.Settings))
            {
                AtomicFile.Write(Path.Combine(AppPaths.DataDirectory, Updating.SettingsBeforeUpdate), File.ReadAllBytes(AppPaths.Settings));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "Settings could not be copied; not installing");
            throw;
        }

        return coordinator.PrepareForUpdateAsync();
    }

    public void Cancel() => coordinator.Resume(SuspendReason.Update);

    public void Exit() => ui.Post(() => Shutdown());
}
