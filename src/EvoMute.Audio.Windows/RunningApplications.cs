using System.Diagnostics;
using EvoMute.Core;

namespace EvoMute.Audio.Windows;

/// <summary>Process names only; needs no administrator rights and opens no other process.</summary>
public sealed class RunningApplications : IRunningApplications
{
    public IReadOnlyCollection<string> GetNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var processes = Process.GetProcesses();
        foreach (var process in processes)
        {
            using (process)
            {
                try
                {
                    names.Add(process.ProcessName);
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Protected or already-exited process.
                }
            }
        }

        return names;
    }
}
