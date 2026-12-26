using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests.PineScript.Host;

/// <summary>
/// Pine phase 11, part 2: a script's <c>alert()</c> calls. The provider passes a call on only from
/// a live chart's run (never a backtest's), never from the chart's first run or an older bar, and
/// as often as the call's frequency says: every call, a call line's first call in a bar, or only
/// the bar's closing run.
/// </summary>
public class PineAlertCallTests
{
    private static string Script(string freq) => $$"""
        //@version=6
        indicator("Caller")
        if close > open
            alert("up at " + str.tostring(close){{freq}})
        plot(close, "c")
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    // Moves on by Step each time it is read, so tests that are not about freq_all spacing are past it.
    private sealed class StepClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 3, 12, 0, 0, 0, TimeSpan.Zero);
        public TimeSpan Step = TimeSpan.FromSeconds(11);
        public override DateTimeOffset GetUtcNow() { var now = _now; _now += Step; return now; }
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class Rig
    {
        public readonly SpyEventBus Bus = new();
        public readonly PineScriptEntry Entry;
        public readonly StepClock Clock = new();
        public bool Live = true;

        public Rig(string source)
        {
            var library = new PineScriptLibrary(
                new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-alertcall-"))), new RuntimeIndicatorRegistry(), Bus);
            Entry = library.Add(source).Entry!;
            Assert.True(Entry.Provider!.CanRun, string.Join("; ", Entry.Provider.Unsupported.Select(u => u.Message)));
            Entry.Provider.Clock = Clock;
        }

        public PineIndicatorProvider Provider => Entry.Provider!;
        public List<PineAlertCallEvent> Calls() => Bus.Log.OfType<PineAlertCallEvent>().ToList();
        public List<string> Said() => Calls().Select(e => e.Message).ToList();

        public IndicatorResultBuffer Full(List<Ohlcv> bars)
        {
            var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
            Provider.Calculate(Entry.Code, bars.ToArray().AsSpan(), Prm(), buffer);
            return buffer;
        }

        public IndicatorResultBuffer Tick(List<Ohlcv> bars)
        {
            var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
            Provider.UpdateLast(Entry.Code, bars.ToArray().AsSpan(), Prm(), buffer);
            return buffer;
        }

        private Dictionary<string, object> Prm()
        {
            var p = new Dictionary<string, object>
            {
                ["__symbol"] = "BTC_USDT", ["__timeframe"] = "1h", ["__provider"] = "MEXC", ["__market"] = "crypto",
            };
            if (Live) p[PineIndicatorProvider.LiveAlertsKey] = true;
            return p;
        }
    }

    // Every bar closes above its open, so every bar calls alert().
    private static List<Ohlcv> Bars(int n)
    {
        var start = new DateTime(2026, 3, 12, 0, 0, 0, DateTimeKind.Utc);
        return Enumerable.Range(0, n)
            .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 102 + i, 99 + i, 101 + i, 10)).ToList();
    }

    private static List<Ohlcv> WithClose(List<Ohlcv> bars, double close)
    {
        var copy = bars.ToList();
        copy[^1] = copy[^1] with { Close = close, High = Math.Max(close, copy[^1].High), Low = Math.Min(close, copy[^1].Low) };
        return copy;
    }

    private static List<Ohlcv> NextBar(List<Ohlcv> bars)
    {
        var copy = bars.ToList();
        var last = copy[^1];
        copy.Add(new Ohlcv(last.Date.AddHours(1), last.Open + 1, last.High + 1, last.Low + 1, last.Open + 2, 10));
        return copy;
    }

    [Fact]
    public void A_script_that_calls_alert_runs_and_its_hidden_part_marks_the_bars_that_called()
    {
        var rig = new Rig("""
            //@version=6
            indicator("Every other")
            if bar_index % 2 == 0
                alert("even")
            plot(close, "c")
            """);
        var part = Assert.Single(rig.Provider.GetIndicators().Single().Components, c => c.PineKind == "alertcall");
        Assert.Equal("Any alert() call", part.DisplayName);
        Assert.False(part.IsVisible);
        Assert.True(part.DefaultIsMuted);
        Assert.False(part.DefaultIsDrawn);

        var buffer = rig.Full(Bars(5));
        Assert.Equal(new double[] { 1, 0, 1, 0, 1 }, buffer.GetResults()[part.Name]);
    }

    [Fact]
    public void A_forming_bar_that_stops_calling_loses_its_mark()
    {
        var rig = new Rig(Script(""));
        var bars = Bars(5);
        string part = rig.Provider.GetIndicators().Single().Components.Single(c => c.PineKind == "alertcall").Name;
        Assert.Equal(1, rig.Full(bars).GetResults()[part][^1]);
        // Bar 4 opened at 104; a tick below it reruns the bar without the call.
        Assert.Equal(0, rig.Tick(WithClose(bars, 103)).GetResults()[part][^1]);
    }

    [Fact]
    public void A_script_without_alert_has_no_alert_part()
    {
        var rig = new Rig("""
            //@version=6
            indicator("Quiet")
            plot(close, "c")
            """);
        Assert.DoesNotContain(rig.Provider.GetIndicators().Single().Components, c => c.PineKind == "alertcall");
    }

    [Fact]
    public void A_backtest_run_says_nothing()
    {
        var rig = new Rig(Script(", alert.freq_all")) { Live = false };
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 110));
        rig.Tick(NextBar(bars));
        Assert.Empty(rig.Calls());
    }

    [Fact]
    public void The_charts_first_run_is_history_and_says_nothing()
    {
        var rig = new Rig(Script(", alert.freq_all"));
        rig.Full(Bars(5));
        Assert.Empty(rig.Calls());
    }

    [Theory]
    [InlineData("")]
    [InlineData(", alert.freq_once_per_bar")]
    public void Once_per_bar_is_the_first_call_in_each_bar(string freq)
    {
        var rig = new Rig(Script(freq));
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Tick(WithClose(bars, 107));
        var next = WithClose(NextBar(bars), 108);
        rig.Tick(next);
        rig.Tick(WithClose(next, 109));

        Assert.Equal(new[] { "up at 106", "up at 108" }, rig.Said());
        Assert.Equal(new[] { bars[^1].Date, next[^1].Date }, rig.Calls().Select(c => c.BarTimeUtc));
    }

    [Fact]
    public void Freq_all_is_every_call_including_the_closing_run()
    {
        var rig = new Rig(Script(", alert.freq_all"));
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Tick(WithClose(bars, 107));
        rig.Tick(NextBar(WithClose(bars, 107)));

        // The new bar closes bar 4 (at 107, its closing run) and runs bar 5 (opens 105, closes 106).
        Assert.Equal(new[] { "up at 106", "up at 107", "up at 107", "up at 106" }, rig.Said());
    }

    [Fact]
    public void Once_per_bar_close_waits_for_the_bar_to_close()
    {
        var rig = new Rig(Script(", alert.freq_once_per_bar_close"));
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Tick(WithClose(bars, 107));
        Assert.Empty(rig.Calls());

        var closed = WithClose(bars, 108);
        rig.Tick(NextBar(closed));
        var call = Assert.Single(rig.Calls());
        Assert.Equal("up at 108", call.Message);
        Assert.Equal(bars[^1].Date, call.BarTimeUtc);
    }

    [Fact]
    public void A_bar_that_stops_calling_before_it_closes_says_nothing_at_its_close()
    {
        var rig = new Rig(Script(", alert.freq_once_per_bar_close"));
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        // Bar 4 opened at 104 and closes below it.
        rig.Tick(NextBar(WithClose(bars, 103)));
        Assert.Empty(rig.Calls());
    }

    [Fact]
    public void A_poll_that_finds_a_new_bar_closes_the_one_before_it_once()
    {
        // A background tab runs the whole chart each poll; the bar before the forming one is the
        // one that just closed, said once however many polls find it.
        var rig = new Rig(Script(", alert.freq_once_per_bar_close"));
        var bars = Bars(5);
        rig.Full(bars);
        var polled = NextBar(bars);
        rig.Full(polled);
        rig.Full(polled);

        var call = Assert.Single(rig.Calls());
        Assert.Equal(bars[^1].Date, call.BarTimeUtc);
        Assert.Equal("up at 105", call.Message);
    }

    [Fact]
    public void A_full_recalculation_does_not_say_old_bars_again()
    {
        var rig = new Rig(Script(""));
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Full(WithClose(bars, 106));
        rig.Full(WithClose(bars, 106));
        Assert.Equal(new[] { "up at 106" }, rig.Said());
    }

    [Fact]
    public void Each_call_line_has_its_own_once_per_bar()
    {
        var rig = new Rig("""
            //@version=6
            indicator("Two")
            if close > open
                alert("first")
            if close > 0
                alert("second")
            plot(close, "c")
            """);
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Tick(WithClose(bars, 107));
        Assert.Equal(new[] { "first", "second" }, rig.Said());
    }

    [Fact]
    public void The_call_names_its_chart_and_script()
    {
        var rig = new Rig(Script(""));
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        var call = Assert.Single(rig.Calls());
        Assert.Equal(rig.Entry.Code, call.IndicatorCode);
        Assert.Equal(new ChartIdentity("crypto", "MEXC", "BTC_USDT", "1h"), call.Identity);
    }

    [Fact]
    public void An_na_message_says_nothing()
    {
        var rig = new Rig("""
            //@version=6
            indicator("Na")
            string m = na
            alert(m, alert.freq_all)
            plot(close, "c")
            """);
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        Assert.Empty(rig.Calls());
    }

    // ── freq_all spacing (Cody, 2026-12-26) ─────────────────────────────────

    [Fact]
    public void Freq_all_says_the_same_message_at_most_once_every_ten_seconds_and_counts_the_rest()
    {
        var rig = new Rig(Script(", alert.freq_all"));
        rig.Clock.Step = TimeSpan.FromSeconds(1);
        var bars = Bars(5);
        rig.Full(bars);
        for (int i = 0; i < 9; i++) rig.Tick(WithClose(bars, 106 + i * 0.5));   // 9 calls, 1 s apart
        rig.Tick(WithClose(bars, 120.25));                                     // 9 s after the first: held
        rig.Tick(WithClose(bars, 121));                                        // 10 s after the first

        // Numbers aside it is one message: the first is said, the next 9 are held and counted, and
        // the one 10 s later is said with its own numbers and the count.
        var calls = rig.Calls();
        Assert.Equal(new[] { "up at 106", "up at 121" }, calls.Select(c => c.Message));
        Assert.Equal(new[] { 0, 9 }, calls.Select(c => c.Repeats));
    }

    [Fact]
    public void Freq_all_spacing_keeps_different_messages_apart()
    {
        var rig = new Rig("""
            //@version=6
            indicator("Two")
            alert(close > 104 ? "long " + str.tostring(close) : "short " + str.tostring(close), alert.freq_all)
            plot(close, "c")
            """);
        rig.Clock.Step = TimeSpan.Zero;
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Tick(WithClose(bars, 103));
        rig.Tick(WithClose(bars, 107));
        rig.Tick(WithClose(bars, 102));

        Assert.Equal(new[] { "long 106", "short 103" }, rig.Said());
    }

    [Fact]
    public void Freq_all_spacing_is_per_chart()
    {
        var rig = new Rig(Script(", alert.freq_all"));
        rig.Clock.Step = TimeSpan.Zero;
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        rig.Tick(WithClose(bars, 107));
        Assert.Single(rig.Calls());

        // The same script on another symbol has its own spacing.
        var other = new Dictionary<string, object>
        {
            ["__symbol"] = "ETH_USDT", ["__timeframe"] = "1h", ["__provider"] = "MEXC", ["__market"] = "crypto",
            [PineIndicatorProvider.LiveAlertsKey] = true,
        };
        void Run(List<Ohlcv> b, bool full)
        {
            var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), b.Count);
            if (full) rig.Provider.Calculate(rig.Entry.Code, b.ToArray().AsSpan(), other, buffer);
            else rig.Provider.UpdateLast(rig.Entry.Code, b.ToArray().AsSpan(), other, buffer);
        }
        Run(bars, full: true);
        Run(WithClose(bars, 108), full: false);
        Assert.Equal(new[] { "BTC_USDT", "ETH_USDT" }, rig.Calls().Select(c => c.Identity.Symbol));
    }

    [Fact]
    public void Once_per_bar_calls_are_not_spaced()
    {
        var rig = new Rig(Script(""));
        rig.Clock.Step = TimeSpan.Zero;
        var bars = Bars(5);
        rig.Full(bars);
        rig.Tick(WithClose(bars, 106));
        var next = NextBar(WithClose(bars, 106));
        rig.Tick(next);
        rig.Tick(NextBar(next));

        Assert.Equal(3, rig.Calls().Count);
        Assert.All(rig.Calls(), c => Assert.Equal(0, c.Repeats));
    }
}
