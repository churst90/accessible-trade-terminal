using AccessibleTrader.Core.PineScript.Host;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

public class PineRunPoolTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly Func<TimeSpan, CancellationToken, Task> NoDelay = (_, _) => Task.CompletedTask;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // A granted turn reaches its caller a moment later (continuations never run inside the pool's lock), so
    // tests read who has a slot from the pool's own counts and await the caller's task.

    [Fact]
    public async Task Runs_start_at_once_up_to_the_slots_and_the_next_is_told_how_many_are_ahead()
    {
        var pool = new PineRunPool(2, 20);
        var a = await pool.WaitTurnAsync("a");
        var b = await pool.WaitTurnAsync("b");
        int? told = null;
        var c = pool.WaitTurnAsync("c", waiting: ahead => told = ahead);
        Assert.False(c.IsCompleted);
        Assert.Equal(1, pool.Waiting);
        Assert.Equal(2, told);
        Assert.Equal(2, pool.Running);
        a.Dispose();
        (await c).Dispose();
        b.Dispose();
        Assert.Equal(0, pool.Running);
    }

    [Fact]
    public async Task A_free_slot_is_not_told_anything()
    {
        var pool = new PineRunPool(2, 20);
        bool told = false;
        using var a = await pool.WaitTurnAsync("a", waiting: _ => told = true, overRate: _ => told = true);
        Assert.False(told);
    }

    [Fact]
    public async Task A_visitor_runs_one_at_a_time_even_with_free_slots()
    {
        var pool = new PineRunPool(6, 20);
        var first = await pool.WaitTurnAsync("a");
        int? told = null;
        var second = pool.WaitTurnAsync("a", waiting: ahead => told = ahead);
        Assert.False(second.IsCompleted);
        Assert.Equal(1, pool.Running);
        Assert.Equal(1, pool.Waiting);
        Assert.Null(told); // only their own run is ahead: not the server's wait
        var other = await pool.WaitTurnAsync("b"); // someone else still starts straight away
        first.Dispose();
        (await second).Dispose();
        other.Dispose();
    }

    [Fact]
    public async Task Free_slots_go_round_the_visitors_in_turn()
    {
        var pool = new PineRunPool(1, 20);
        var order = new List<string>();
        var x = await pool.WaitTurnAsync("x");
        var a1 = pool.WaitTurnAsync("a");
        var a2 = pool.WaitTurnAsync("a");
        var a3 = pool.WaitTurnAsync("a");
        var b1 = pool.WaitTurnAsync("b");
        var c1 = pool.WaitTurnAsync("c");
        var left = new Dictionary<Task<IDisposable>, string> { [a1] = "a1", [a2] = "a2", [a3] = "a3", [b1] = "b1", [c1] = "c1" };
        x.Dispose();
        while (left.Count > 0)
        {
            // One slot: exactly one run has it at a time.
            var turn = await Task.WhenAny(left.Keys).WaitAsync(Patience);
            Assert.Equal(1, pool.Running);
            Assert.Equal(left.Count - 1, pool.Waiting);
            order.Add(left[turn]);
            left.Remove(turn);
            (await turn).Dispose();
        }
        Assert.Equal(new[] { "a1", "b1", "c1", "a2", "a3" }, order);
    }

    [Fact]
    public async Task Ahead_counts_other_visitors_runs_that_start_first_in_turn_order()
    {
        var pool = new PineRunPool(1, 20);
        var told = new Dictionary<string, int>();
        using var x = await pool.WaitTurnAsync("x");
        _ = pool.WaitTurnAsync("a", waiting: n => told["a1"] = n);
        _ = pool.WaitTurnAsync("a", waiting: n => told["a2"] = n);
        _ = pool.WaitTurnAsync("a", waiting: n => told["a3"] = n);
        _ = pool.WaitTurnAsync("b", waiting: n => told["b1"] = n);
        _ = pool.WaitTurnAsync("b", waiting: n => told["b2"] = n);
        // x runs, then a1 b1 a2 b2 a3. When asked, a's runs had only x ahead from others; b1 has x and a1,
        // b2 has x, a1 and a2.
        Assert.Equal(1, told["a1"]);
        Assert.Equal(1, told["a2"]);
        Assert.Equal(1, told["a3"]);
        Assert.Equal(2, told["b1"]);
        Assert.Equal(3, told["b2"]);
    }

    [Fact]
    public async Task A_visitor_over_the_runs_a_minute_waits_for_the_oldest_to_age_out()
    {
        var clock = new Clock();
        TimeSpan? delayed = null;
        var pool = new PineRunPool(6, 3, clock, (wait, _) =>
        {
            delayed = wait;
            clock.Now += wait;
            return Task.CompletedTask;
        });
        for (int i = 0; i < 3; i++)
        {
            (await pool.WaitTurnAsync("a", "RSI")).Dispose();
            clock.Now += TimeSpan.FromSeconds(10);
        }
        TimeSpan? told = null;
        (await pool.WaitTurnAsync("a", "RSI", overRate: w => told = w)).Dispose();
        Assert.Equal(TimeSpan.FromSeconds(30), told);
        Assert.Equal(told, delayed);
        // Another visitor, or the same visitor's other script, is not slowed by it.
        bool otherTold = false;
        (await pool.WaitTurnAsync("b", "RSI", overRate: _ => otherTold = true)).Dispose();
        (await pool.WaitTurnAsync("a", "MACD", overRate: _ => otherTold = true)).Dispose();
        Assert.False(otherTold);
    }

    [Fact]
    public async Task Each_minute_the_script_has_its_runs_again_and_no_more()
    {
        var clock = new Clock();
        var pool = new PineRunPool(6, 3, clock, (wait, _) => { clock.Now += wait; return Task.CompletedTask; });
        TimeSpan? told = null;
        for (int i = 0; i < 3; i++) (await pool.WaitTurnAsync("a", "RSI", overRate: w => told = w)).Dispose();
        clock.Now += TimeSpan.FromSeconds(61);
        // A new minute: three more at once, then the fourth waits for the first of those to age out.
        for (int i = 0; i < 3; i++) (await pool.WaitTurnAsync("a", "RSI", overRate: w => told = w)).Dispose();
        Assert.Null(told);
        (await pool.WaitTurnAsync("a", "RSI", overRate: w => told = w)).Dispose();
        Assert.Equal(PineRunPool.RateWindow, told);
    }

    [Fact]
    public async Task Runs_asked_for_together_are_counted_as_they_are_admitted()
    {
        var clock = new Clock();
        int overRate = 0;
        var pool = new PineRunPool(1, 2, clock, (wait, _) => { clock.Now += wait; return Task.CompletedTask; });
        var first = await pool.WaitTurnAsync("a");
        var queued = pool.WaitTurnAsync("a");
        // Two admitted (one running, one waiting): the third is over the limit before either ends.
        var third = pool.WaitTurnAsync("a", overRate: _ => overRate++);
        Assert.Equal(1, overRate);
        first.Dispose();
        (await queued).Dispose();
        (await third).Dispose();
    }

    [Fact]
    public async Task A_check_counts_against_the_runs_a_minute()
    {
        var clock = new Clock();
        var pool = new PineRunPool(6, 2, clock, NoDelay);
        Assert.True(pool.TryCountRun("a", "RSI", out _));
        (await pool.WaitTurnAsync("a", "RSI")).Dispose();
        clock.Now += TimeSpan.FromSeconds(15);
        Assert.False(pool.TryCountRun("a", "RSI", out var wait));
        Assert.Equal(TimeSpan.FromSeconds(45), wait);
        clock.Now += wait;
        Assert.True(pool.TryCountRun("a", "RSI", out _));
    }

    [Fact]
    public async Task A_cancelled_wait_leaves_the_queue_and_the_next_gets_the_slot()
    {
        var pool = new PineRunPool(1, 20);
        var x = await pool.WaitTurnAsync("x");
        using var cts = new CancellationTokenSource();
        var a = pool.WaitTurnAsync("a", ct: cts.Token);
        var b = pool.WaitTurnAsync("b");
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.Equal(1, pool.Waiting);
        x.Dispose();
        (await b).Dispose();
        Assert.Equal(0, pool.Running);
        Assert.Equal(0, pool.Waiting);
    }

    [Fact]
    public async Task More_slots_start_waiting_runs_at_once()
    {
        var pool = new PineRunPool(1, 20);
        var x = await pool.WaitTurnAsync("x");
        var a = pool.WaitTurnAsync("a");
        var b = pool.WaitTurnAsync("b");
        pool.Resize(3, 20);
        Assert.Equal(3, pool.Running);
        Assert.Equal(0, pool.Waiting);
        x.Dispose();
        (await a.WaitAsync(Patience)).Dispose();
        (await b.WaitAsync(Patience)).Dispose();
    }

    [Fact]
    public async Task Ending_a_turn_twice_frees_one_slot()
    {
        var pool = new PineRunPool(1, 20);
        var a = await pool.WaitTurnAsync("a");
        var b = pool.WaitTurnAsync("b");
        var c = pool.WaitTurnAsync("c");
        a.Dispose();
        a.Dispose();
        Assert.Equal(1, pool.Running); // b has the slot, c still waits
        Assert.Equal(1, pool.Waiting);
        (await b.WaitAsync(Patience)).Dispose();
        (await c.WaitAsync(Patience)).Dispose();
    }
}
