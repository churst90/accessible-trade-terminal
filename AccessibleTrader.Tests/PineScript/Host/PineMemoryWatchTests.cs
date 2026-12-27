using AccessibleTrader.Core.PineScript.Host;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

// The website's memory watchdog (Cody, 2026-12-27): over the limit Pine scripts pause for everyone, and they
// start again under 85% of it.
public class PineMemoryWatchTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private const long Mb = 1 << 20;

    [Fact]
    public void Over_the_limit_pauses_and_under_85_percent_of_it_resumes()
    {
        var clock = new Clock();
        long used = 900 * Mb;
        var watch = new PineMemoryWatch(() => 1000 * Mb, () => used, clock);
        Assert.False(watch.Over);

        used = 1000 * Mb; // at the limit is fine
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.False(watch.Over);

        used = 1001 * Mb;
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.True(watch.Over);

        used = 851 * Mb; // under the limit but not yet under 85% of it
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.True(watch.Over);

        used = 849 * Mb;
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.False(watch.Over);
    }

    [Fact]
    public void The_process_is_read_at_most_once_a_second()
    {
        var clock = new Clock();
        int reads = 0;
        var watch = new PineMemoryWatch(() => 1000 * Mb, () => { reads++; return 2000 * Mb; }, clock);
        Assert.True(watch.Over);
        Assert.True(watch.Over);
        Assert.Equal(1, reads);
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.True(watch.Over);
        Assert.Equal(2, reads);
    }

    [Fact]
    public void A_limit_of_zero_turns_the_watchdog_off_at_once()
    {
        var clock = new Clock();
        long limit = 1000 * Mb;
        var watch = new PineMemoryWatch(() => limit, () => 2000 * Mb, clock);
        Assert.True(watch.Over);
        limit = 0;
        Assert.False(watch.Over);
    }

    [Fact]
    public void By_default_it_reads_the_working_set()
    {
        var watch = new PineMemoryWatch(() => 1);
        Assert.True(watch.Over);
        Assert.False(new PineMemoryWatch(() => long.MaxValue).Over);
    }
}
