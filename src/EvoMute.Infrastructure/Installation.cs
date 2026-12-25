using Microsoft.Extensions.Logging.Abstractions;
using EvoMute.App;
using EvoMute.Core;

namespace EvoMute.Infrastructure;

/// <summary>What the installer and the updater ask of the application before they replace or remove its files.</summary>
public static class Installation
{
    /// <summary>Asks a running copy to restore audio and exit. The installer gives this a limited time.</summary>
    /// <returns>True when the running copy exited cleanly; false if recovery was attempted directly after timeout.</returns>
    public static bool StopRunningCopy()
    {
        if (!SingleInstance.RequestExit(TimeSpan.FromSeconds(10)))
        {
            Watchdog.RestoreFromJournal(ownerProcessId: null);
            return false;
        }

        return true;
    }

    /// <summary>Removes what would outlive the program; settings, logs and the journal stay.</summary>
    public static void Remove()
    {
        if (StopRunningCopy())
        {
            Watchdog.RestoreFromJournal(ownerProcessId: null);
        }

        new StartupManager(NullLogger<StartupManager>.Instance).Apply(enabled: false);
    }
}
