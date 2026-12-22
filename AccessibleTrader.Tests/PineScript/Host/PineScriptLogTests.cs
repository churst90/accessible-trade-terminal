using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 7: a script's log.* messages reach its log in the script panel, one run's worth per chart
// and bar, newest first, and the first error of the session is said once.
public class PineScriptLogTests
{
    private const string Logging = """
        //@version=6
        indicator("Logger")
        if bar_index == 1
            log.info("first {0,number,#}", bar_index)
        if barstate.isrealtime
            log.warning("last close {0,number,#}", close)
        if close > 1000
            log.error("too high")
        plot(close, "c")
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private sealed class Rig
    {
        public readonly SpyEventBus Bus = new();
        public readonly PineScriptLibrary Library;
        public readonly PineScriptEntry Entry;

        public Rig(string source = Logging)
        {
            Library = new PineScriptLibrary(
                new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-log-"))), new RuntimeIndicatorRegistry(), Bus);
            Entry = Library.Add(source).Entry!;
        }

        public PineScriptLog Log => Library.LogFor(Entry.Id);
        public List<string> Said() => Bus.Log.OfType<FeedbackRequestEvent>().Select(e => e.Message ?? "").ToList();

        public void Full(List<Ohlcv> bars, string symbol = "BTC_USDT") =>
            Entry.Provider!.Calculate(Entry.Code, bars.ToArray().AsSpan(), Prm(symbol),
                new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count));

        public void Tick(List<Ohlcv> bars, string symbol = "BTC_USDT") =>
            Entry.Provider!.UpdateLast(Entry.Code, bars.ToArray().AsSpan(), Prm(symbol),
                new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count));

        private static Dictionary<string, object> Prm(string symbol) => new()
        {
            ["__symbol"] = symbol, ["__timeframe"] = "1h", ["__provider"] = "MEXC",
        };
    }

    private static List<Ohlcv> Bars(int n, double last = double.NaN)
    {
        var start = new DateTime(2026, 3, 12, 0, 0, 0, DateTimeKind.Utc);
        var bars = Enumerable.Range(0, n)
            .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 102 + i, 99 + i, 101 + i, 10)).ToList();
        if (!double.IsNaN(last)) bars[^1] = bars[^1] with { Close = last, High = Math.Max(last, bars[^1].High) };
        return bars;
    }

    [Fact]
    public void A_full_run_writes_newest_first_with_the_chart_and_level()
    {
        var rig = new Rig();
        var bars = Bars(5);
        rig.Full(bars);
        Assert.Collection(rig.Log.Entries,
            e =>
            {
                Assert.Equal((PineLogLevel.Warning, "last close 105", "BTC_USDT 1h, MEXC"), (e.Level, e.Message, e.Chart));
                Assert.Equal(bars[4].Date, e.BarTimeUtc);
            },
            e => Assert.Equal((PineLogLevel.Info, "first 1", bars[1].Date), (e.Level, e.Message, e.BarTimeUtc)));
    }

    [Fact]
    public void Running_again_replaces_and_does_not_add_a_second_copy()
    {
        var rig = new Rig();
        rig.Full(Bars(5));
        rig.Full(Bars(5));
        Assert.Equal(2, rig.Log.Entries.Count);
    }

    [Fact]
    public void Live_ticks_keep_one_message_for_the_forming_bar()
    {
        var rig = new Rig();
        rig.Full(Bars(5));
        rig.Tick(Bars(5, last: 150));
        rig.Tick(Bars(5, last: 151));
        Assert.Equal(new[] { "last close 151", "first 1" }, rig.Log.Entries.Select(e => e.Message));
        rig.Tick(Bars(6));
        Assert.Equal(new[] { "last close 106", "last close 105", "first 1" }, rig.Log.Entries.Select(e => e.Message));
    }

    [Fact]
    public void A_tick_that_logs_nothing_leaves_the_log_alone()
    {
        // An open log view redraws on Changed; a tick must not rewrite the chart's history.
        var rig = new Rig("""
            //@version=6
            indicator("History only")
            if bar_index < 3 and barstate.isconfirmed
                log.info("bar {0,number,#}", bar_index)
            plot(close)
            """);
        rig.Full(Bars(5));
        int changed = 0;
        rig.Log.Changed += () => changed++;
        rig.Tick(Bars(5, last: 150));
        rig.Tick(Bars(6));
        Assert.Equal(0, changed);
        Assert.Equal(3, rig.Log.Entries.Count);
    }

    [Fact]
    public void Each_chart_keeps_its_own_messages()
    {
        var rig = new Rig();
        rig.Full(Bars(5), "BTC_USDT");
        rig.Full(Bars(5), "ETH_USDT");
        rig.Full(Bars(5), "BTC_USDT");
        Assert.Equal(4, rig.Log.Entries.Count);
        Assert.Equal(2, rig.Log.Entries.Count(e => e.Chart.StartsWith("ETH_USDT", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_first_error_of_the_session_is_said_once()
    {
        var rig = new Rig();
        rig.Full(Bars(5));
        Assert.DoesNotContain(rig.Said(), s => s.Contains("wrote an error", StringComparison.Ordinal));
        rig.Full(Bars(5, last: 2000));
        rig.Full(Bars(5, last: 3000));
        rig.Full(Bars(5, last: 2000), "ETH_USDT");
        Assert.Equal(new[] { "Logger wrote an error to its log. Open the script panel, then View log." },
            rig.Said().Where(s => s.Contains("wrote an error", StringComparison.Ordinal)));
        Assert.Contains(rig.Log.Entries, e => e.Level == PineLogLevel.Error && e.Message == "too high");
    }

    [Fact]
    public void The_log_is_capped_to_the_newest_entries()
    {
        var rig = new Rig("""
            //@version=6
            indicator("Flood")
            log.info("bar {0,number,#}", bar_index)
            plot(close)
            """);
        rig.Full(Bars(300), "A");
        rig.Full(Bars(300), "B");
        var all = rig.Log.Entries;
        Assert.Equal(PineScriptLog.MaxEntries, all.Count);
        Assert.Equal(Bars(300)[^1].Date, all[0].BarTimeUtc);
        Assert.True(all.Zip(all.Skip(1)).All(p => p.First.BarTimeUtc >= p.Second.BarTimeUtc), "not newest first");
    }

    [Fact]
    public void An_edit_keeps_the_log_and_a_delete_drops_it()
    {
        var rig = new Rig();
        rig.Full(Bars(5));
        var log = rig.Log;
        Assert.True(rig.Library.UpdateSource(rig.Entry.Id, Logging.Replace("first", "opening")).Ok);
        Assert.Same(log, rig.Library.LogFor(rig.Entry.Id));
        var edited = rig.Library.Find(rig.Entry.Id)!;
        edited.Provider!.Calculate(edited.Code, Bars(5).ToArray().AsSpan(),
            new Dictionary<string, object> { ["__symbol"] = "BTC_USDT", ["__timeframe"] = "1h", ["__provider"] = "MEXC" },
            new IndicatorResultBuffer(new Dictionary<string, double[]>(), 5));
        Assert.Contains(log.Entries, e => e.Message == "opening 1");
        Assert.DoesNotContain(log.Entries, e => e.Message == "first 1");

        Assert.True(rig.Library.Delete(rig.Entry.Id));
        Assert.NotSame(log, rig.Library.LogFor(rig.Entry.Id));
    }

    [Fact]
    public void Clear_empties_it()
    {
        var rig = new Rig();
        rig.Full(Bars(5));
        int changed = 0;
        rig.Log.Changed += () => changed++;
        rig.Log.Clear();
        Assert.Empty(rig.Log.Entries);
        Assert.Equal(1, changed);
    }
}
