using EvoMute.Audio.Windows;
using Microsoft.Extensions.Logging.Abstractions;

namespace EvoMute.IntegrationTests;

public class MediaPlaybackTests
{
    /// <summary>Reaches the real Windows media controls, without touching any player.</summary>
    [Fact]
    public void Resume_reaches_Windows_and_clears_the_journal()
    {
        var journal = Path.Combine(Path.GetTempPath(), "evomute-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(journal, "no-such-player");
        try
        {
            var media = new MediaPlayback(journal, NullLogger<MediaPlayback>.Instance);
            media.Pause(_ => false);
            media.Resume();

            Assert.False(File.Exists(journal)); // kept when Windows did not answer
        }
        finally
        {
            File.Delete(journal);
        }
    }
}
