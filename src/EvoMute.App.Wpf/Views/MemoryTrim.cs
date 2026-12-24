using System.Runtime;
using System.Runtime.InteropServices;

namespace EvoMute.Desktop.Views;

/// <summary>
/// What a closed window leaves behind: collects the dead window and hands unused pages back to Windows. The themes and
/// Windows Presentation Foundation itself stay loaded; they cannot be removed from a running process.
/// </summary>
internal static class MemoryTrim
{
    public static void Run()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        EmptyWorkingSet(self.Handle);
    }

    [DllImport("psapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(nint process);
}
