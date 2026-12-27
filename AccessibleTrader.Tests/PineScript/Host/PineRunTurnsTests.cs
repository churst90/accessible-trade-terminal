using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

// The website's shared turns as a chart meets them (Cody, 2026-12-27): a full run of a Pine script waits
// for its turn and ends it when done, a live update waits only when it must run the whole history again,
// the desktop never waits, and the wait is said on the chart in front of the visitor.
public class PineRunTurnsTests
{
    private const string Script = "//@version=6\nindicator(\"Turns\")\nplot(close, \"c\")";
    private const string Plot = "p0"; // the provider names outputs by position, not by title
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Chart
    {
        public readonly SpyEventBus Bus = new();
        public readonly PineRunPool Pool = new(1, 20);
        public readonly PineIndicatorProvider Provider;
        public readonly IndicatorEngine Engine;
        public readonly string Code;
        public readonly Ohlcv[] Bars;
        public readonly Clock Time = new();
        public bool On = true;

        public Chart(bool website = true)
        {
            Provider = new PineIndicatorProvider(Script, eventBus: Bus);
            if (website) Provider.Turns = new PineRunTurns(Pool, () => "me", time: Time, enabled: () => On);
            var providers = new List<IIndicatorProvider> { Provider };
            Engine = new IndicatorEngine(new IndicatorService(providers, NullLogger<IndicatorService>.Instance),
                new CustomIndicatorRegistry(), providers);
            Code = Provider.GetIndicators().Single().Code;
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Bars = Enumerable.Range(0, 6)
                .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 103 + i, 98 + i, 101 + i, 10)).ToArray();
        }

        public async Task<Dictionary<string, double[]>> Run(Dictionary<string, object>? parameters = null) =>
            (await Engine.CalculateWithBandsAsync(Code, Bars[..5], parameters ?? new(), CancellationToken.None)).Results;

        public Task<Dictionary<string, double>> Update(int bars, Dictionary<string, double[]> previous) =>
            Engine.CalculateIncrementalAsync(Code, Bars[..bars], new(), previous, CancellationToken.None);

        // The run is queued behind the other visitor, not granted and still on its way to the caller.
        public async Task Queued()
        {
            var until = DateTime.UtcNow + Patience;
            while (Pool.Waiting != 1)
            {
                Assert.True(DateTime.UtcNow < until, "the run never queued");
                await Task.Delay(5);
            }
            Assert.Equal(1, Pool.Running);
        }

        public List<string?> Said => Bus.Log.OfType<FeedbackRequestEvent>().Select(e => e.Message).ToList();
    }

    [Fact]
    public async Task A_full_run_waits_while_another_visitor_has_the_only_slot_and_ends_its_turn_when_done()
    {
        var chart = new Chart();
        var other = await chart.Pool.WaitTurnAsync("other");
        var run = chart.Run();
        await chart.Queued();
        Assert.False(run.IsCompleted);
        other.Dispose();
        Assert.NotEmpty(await run.WaitAsync(Patience));
        Assert.Equal(0, chart.Pool.Running);
    }

    [Fact]
    public async Task On_the_desktop_a_script_takes_no_turn()
    {
        var chart = new Chart(website: false);
        using var other = await chart.Pool.WaitTurnAsync("other");
        Assert.Null(await chart.Provider.TakeTurnAsync(chart.Code, chart.Bars, new(), update: false, CancellationToken.None));
        Assert.NotEmpty(await chart.Run().WaitAsync(Patience));
    }

    [Fact]
    public async Task A_tick_and_a_bar_closing_take_no_turn()
    {
        var chart = new Chart();
        var previous = await chart.Run();
        using var other = await chart.Pool.WaitTurnAsync("other");
        // Both finish while another visitor holds the only slot.
        Assert.NotEmpty(await chart.Update(5, previous).WaitAsync(Patience));
        Assert.NotEmpty(await chart.Update(6, previous).WaitAsync(Patience));
    }

    [Fact]
    public async Task An_update_that_must_run_the_whole_history_waits_for_its_turn()
    {
        var chart = new Chart();
        var other = await chart.Pool.WaitTurnAsync("other");
        // A first update on a chart with no runner kept runs the whole history.
        var update = chart.Update(5, new() { [Plot] = new double[4] });
        await chart.Queued();
        Assert.False(update.IsCompleted);
        other.Dispose();
        Assert.NotEmpty(await update.WaitAsync(Patience));
    }

    [Fact]
    public async Task The_wait_is_said_on_the_chart_in_front_of_the_visitor_only()
    {
        var chart = new Chart();
        var other = await chart.Pool.WaitTurnAsync("other");
        var behind = chart.Run();
        Assert.Empty(chart.Said);
        other.Dispose();
        await behind.WaitAsync(Patience);

        var focused = new Chart();
        other = await focused.Pool.WaitTurnAsync("other");
        var run = focused.Run(new() { [PineIndicatorProvider.FocusedChartKey] = true });
        Assert.Equal(new[] { "Waiting for the server: 1 script ahead of yours." }, focused.Said);
        other.Dispose();
        await run.WaitAsync(Patience);
    }

    [Theory]
    [InlineData(1, 0, "Waiting for the server: 1 script ahead of yours.")]
    [InlineData(3, 0, "Waiting for the server: 3 scripts ahead of yours.")]
    [InlineData(0, 30, "RSI is slowed for 30 seconds because it ran too often. No action needed.")]
    [InlineData(0, 0.4, "RSI is slowed for 1 second because it ran too often. No action needed.")]
    public void What_the_wait_says(int ahead, double seconds, string expected)
    {
        Assert.Equal(expected, PineIndicatorProvider.WaitSentence("RSI", new PineTurnWait(ahead, TimeSpan.FromSeconds(seconds))));
    }

    [Fact]
    public async Task Waiting_is_said_at_most_once_every_ten_seconds()
    {
        var clock = new Clock();
        var pool = new PineRunPool(1, 20, clock);
        using var other = await pool.WaitTurnAsync("other");
        var turns = new PineRunTurns(pool, () => "me", time: clock);
        var said = new List<PineTurnWait>();
        _ = turns.TakeAsync("RSI", said.Add, CancellationToken.None);
        _ = turns.TakeAsync("MACD", said.Add, CancellationToken.None);
        Assert.Single(said);
        clock.Now += PineRunTurns.SayEvery;
        _ = turns.TakeAsync("CCI", said.Add, CancellationToken.None);
        Assert.Equal(2, said.Count);
    }

    [Fact]
    public async Task Paused_a_script_takes_no_turn_draws_nothing_and_says_so_once_a_minute()
    {
        var chart = new Chart { On = false };
        using var other = await chart.Pool.WaitTurnAsync("other");
        // Another visitor holds the only slot, yet the paused run does not wait for it.
        var paused = await chart.Run().WaitAsync(Patience);
        Assert.All(paused[Plot], v => Assert.True(double.IsNaN(v)));
        Assert.Equal(new[] { PineRunTurns.PausedSentence }, chart.Said);

        await chart.Run().WaitAsync(Patience);
        await chart.Update(6, paused).WaitAsync(Patience);
        Assert.Single(chart.Said);
        chart.Time.Now += PineRunTurns.SayPausedEvery;
        await chart.Run().WaitAsync(Patience);
        Assert.Equal(2, chart.Said.Count);
    }

    [Fact]
    public async Task Turned_back_on_the_next_update_runs_the_script_in_full()
    {
        var chart = new Chart { On = false };
        var paused = await chart.Run();
        chart.On = true;
        var update = await chart.Update(6, paused).WaitAsync(Patience);
        Assert.Equal(106, update[Plot]);
    }

    [Fact]
    public async Task The_settings_are_read_on_every_ask()
    {
        var pool = new PineRunPool(1, 20);
        var slots = 1;
        var turns = new PineRunTurns(pool, () => "me", () => (slots, 20));
        var first = await turns.TakeAsync("RSI", _ => { }, CancellationToken.None);
        slots = 3;
        var second = turns.TakeAsync("MACD", _ => { }, CancellationToken.None);
        Assert.Equal(3, pool.Slots);
        first.Dispose();
        (await second.WaitAsync(Patience)).Dispose();
    }

    [Fact]
    public async Task Each_visitor_is_named_when_they_ask()
    {
        var pool = new PineRunPool(6, 20);
        var who = "guest-1";
        var turns = new PineRunTurns(pool, () => who);
        using var guest = await turns.TakeAsync("RSI", _ => { }, CancellationToken.None);
        // Signed in: a different visitor, so their run does not wait behind the guest's.
        who = "user-1";
        using var signedIn = await turns.TakeAsync("RSI", _ => { }, CancellationToken.None).WaitAsync(Patience);
        Assert.Equal(2, pool.Running);
    }
}
