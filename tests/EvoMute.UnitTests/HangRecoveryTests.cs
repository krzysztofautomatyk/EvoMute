using EvoMute.Core;
using EvoMute.Infrastructure;

namespace EvoMute.UnitTests;

public sealed class HangRecoveryTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("evomute-hang").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_beating_worker_is_never_reported()
    {
        long beat = 0;
        var reports = 0;
        var monitor = new StallMonitor(() => beat, limit: 3, () => reports++);

        for (var i = 0; i < 20; i++)
        {
            beat++;
            monitor.Check();
        }

        Assert.Equal(0, reports);
    }

    [Fact]
    public void A_stopped_worker_is_reported_once_after_the_limit()
    {
        long beat = 7;
        var reports = 0;
        var monitor = new StallMonitor(() => beat, limit: 3, () => reports++);

        monitor.Check(); // the first look only learns the value
        monitor.Check();
        monitor.Check();
        Assert.Equal(0, reports);
        monitor.Check();
        monitor.Check();

        Assert.Equal(1, reports);
    }

    [Fact]
    public void Progress_starts_the_count_again()
    {
        long beat = 0;
        var reports = 0;
        var monitor = new StallMonitor(() => beat, limit: 2, () => reports++);

        monitor.Check();
        monitor.Check();
        beat++;
        monitor.Check();
        monitor.Check();

        Assert.Equal(0, reports);
    }

    [Fact]
    public void Only_the_process_that_asked_is_replaced_and_not_twice_in_a_row()
    {
        Assert.False(HangRecovery.TakeRestartRequest(_directory, 42));

        HangRecovery.RequestRestart(_directory, 41);
        Assert.False(HangRecovery.TakeRestartRequest(_directory, 42));
        Assert.False(HangRecovery.TakeRestartRequest(_directory, 41)); // taken with the first look

        HangRecovery.RequestRestart(_directory, 42);
        Assert.True(HangRecovery.TakeRestartRequest(_directory, 42));

        HangRecovery.RequestRestart(_directory, 43);
        Assert.False(HangRecovery.TakeRestartRequest(_directory, 43));
    }
}
