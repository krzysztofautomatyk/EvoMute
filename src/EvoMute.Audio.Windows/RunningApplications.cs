using System.Diagnostics;
using EvoMute.Core;

namespace EvoMute.Audio.Windows;

/// <summary>Process names only; needs no administrator rights and opens no other process.</summary>
public sealed class RunningApplications : IRunningApplications
{
    public IReadOnlyCollection<string> GetNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                names.Add(process.ProcessName);
            }
        }

        return names;
    }
}
