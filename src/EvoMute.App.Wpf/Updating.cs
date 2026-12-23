using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Locators;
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

    public static IServiceCollection AddUpdates(this IServiceCollection services) => services
        .AddSingleton(p => new UpdateStore(
            Path.Combine(AppPaths.DataDirectory, "update.json"), p.GetRequiredService<ILoggerFactory>().CreateLogger("Updates")))
        .AddSingleton<IUpdateBackend>(_ => new VelopackBackend(
            new UpdateLocations(Repository, _testFeed), Path.Combine(AppPaths.DataDirectory, "rollback")))
        .AddSingleton<UpdateHost>()
        .AddSingleton<IUpdateHost>(p => p.GetRequiredService<UpdateHost>())
        .AddSingleton(p => new UpdateCoordinator(
            p.GetRequiredService<IUpdateBackend>(),
            p.GetRequiredService<IUpdateHost>(),
            p.GetRequiredService<UpdateStore>(),
            () => p.GetRequiredService<SettingsService>().Current is var s
                ? new UpdatePreferences(s.UpdateMode, s.UpdateChannel)
                : default!,
            p.GetRequiredService<ILoggerFactory>().CreateLogger("Updates")));

    // Set at build time once there is a public repository: -p:EvoMuteUpdateRepository=...
    private static string Repository => typeof(Updating).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "UpdateRepository")?.Value ?? "";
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
                File.Copy(AppPaths.Settings, Path.Combine(AppPaths.DataDirectory, "settings.before-update.json"), overwrite: true);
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
