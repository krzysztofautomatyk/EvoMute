using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.Desktop.Tests;

public class RecoveryLockTests
{
    [Fact]
    public void Restore_leaves_the_journals_alone_while_another_process_recovers()
    {
        File.WriteAllText(AppPaths.MediaJournal, "no-such-player");
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        // A thread of its own: the lock lets its owner in again.
        var other = new Thread(() => SingleInstance.HoldRecovery(() =>
        {
            held.Set();
            release.Wait();
            return true;
        }));
        other.Start();
        try
        {
            Assert.True(held.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

            Assert.False(Watchdog.RestoreFromJournal(ownerProcessId: null, TimeSpan.FromMilliseconds(100)));
            Assert.True(File.Exists(AppPaths.MediaJournal));
        }
        finally
        {
            release.Set();
            other.Join();
            File.Delete(AppPaths.MediaJournal);
        }
    }
}
