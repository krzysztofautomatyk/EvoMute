namespace EvoMute.Desktop.Views;

/// <summary>
/// Gently nudges the GC after the settings window closes without forcing stop-the-world compaction or paging out
/// the audio thread and VAD model weights.
/// </summary>
internal static class MemoryTrim
{
    public static void Run() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
}
