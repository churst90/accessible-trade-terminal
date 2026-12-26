using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// request.security for another symbol (item 1, 2026-12-26): the host hands over that symbol's bars at
// the requested timeframe (PineRuntimeOptions.SymbolBars). The oracle: the chart's own bars, handed over
// as another symbol's, give exactly what the chart's own symbol gives through the paths already checked
// against TradingView (higher timeframes built from the chart's bars, lower ones from LowerBars).
public class PineOtherSymbolTests
{
    // Monday 2024-01-01 00:00 UTC.
    private const long Start = 1_704_067_200_000;
    private const long Minute = 60_000;
    private const long Day = 1440 * Minute;
    private const double N = double.NaN;
    private const string Other = "BINANCE:ETHUSDT";

    private static PineBar Bar(long time, double close, double volume = 1) =>
        new(time, close, close + 2, close - 1, close, volume);

    private static List<PineBar> Bars(int count, long periodMs, long start = Start) =>
        Enumerable.Range(0, count).Select(i => Bar(start + i * periodMs, i, 10 + i)).ToList();

    // Bars of periodMs made from finer bars, as a venue would give them.
    private static List<PineBar> Join(IReadOnlyList<PineBar> bars, long periodMs) =>
        bars.GroupBy(b => b.Time - (b.Time - Start) % periodMs)
            .Select(g => new PineBar(g.Key, g.First().Open, g.Max(b => b.High), g.Min(b => b.Low), g.Last().Close,
                g.Sum(b => b.Volume)))
            .ToList();

    private static PineRuntimeOptions Options(string timeframe, int multiplier,
        Func<string, string, PineSymbolAnswer>? symbolBars = null,
        Func<string, IReadOnlyList<PineBar>?>? lower = null) => new()
    {
        TimeframePeriod = timeframe,
        TimeframeMultiplier = multiplier,
        SymbolInfo = new PineSymbolInfo { TickerId = "MEXC:BTCUSDT", Type = "crypto" },
        SymbolBars = symbolBars,
        LowerBars = lower,
    };

    private static Func<string, string, PineSymbolAnswer> Serve(Dictionary<string, IReadOnlyList<PineBar>> byTimeframe,
        PineSymbolInfo? info = null) =>
        (symbol, tf) => symbol == Other && byTimeframe.TryGetValue(tf, out var bars)
            ? new PineSymbolAnswer(PineSymbolStatus.Found, bars, info, "Binance")
            : new PineSymbolAnswer(PineSymbolStatus.NotListed, Message: "not here");

    private static PineRunner Create(string body, PineRuntimeOptions options) =>
        PineRuntimeTestSupport.CreateRunner("//@version=6\nindicator(\"t\")\n" + body, options);

    private static PineRunner Run(string body, IReadOnlyList<PineBar> chart, PineRuntimeOptions options)
    {
        var runner = Create(body, options);
        runner.RunHistory(chart);
        Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static string[] Values(PineRunner runner, string title = "x") =>
        PineRuntimeTestSupport.Plot(runner, title).Select(v => double.IsNaN(v) ? "na" : v.ToString("R")).ToArray();

    // The runtime ends a stop with the bar it happened on.
    private static void Stopped(string sentence, PineRunner runner) =>
        Assert.Equal(sentence.TrimEnd('.') + ", on bar 0.", runner.Error?.Message);

    private static string[] Text(params double[] values) =>
        values.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")).ToArray();

    // The same body run with the chart's own symbol and with the other symbol fed the chart's bars.
    private static (string[] Own, string[] Other) Both(string body, IReadOnlyList<PineBar> chart, string timeframe,
        int multiplier, Dictionary<string, IReadOnlyList<PineBar>> served, Func<string, IReadOnlyList<PineBar>?>? lower = null)
    {
        var own = Run(string.Format(body, "syminfo.tickerid"), chart, Options(timeframe, multiplier, lower: lower));
        var other = Run(string.Format(body, "\"" + Other + "\""), chart, Options(timeframe, multiplier, Serve(served)));
        return (Values(own), Values(other));
    }

    [Theory]
    [InlineData("close")]
    [InlineData("ta.cum(close)")]
    [InlineData("high - low[1]")]
    [InlineData("volume")]
    public void A_higher_timeframe_matches_the_charts_own_with_every_lookahead_and_gaps(string expression)
    {
        var quarters = Bars(13, 15 * Minute);
        var hours = Join(quarters, 60 * Minute);
        foreach (string args in new[] { "", ", lookahead = barmerge.lookahead_on", ", gaps = barmerge.gaps_on",
                     ", gaps = barmerge.gaps_on, lookahead = barmerge.lookahead_on" })
        {
            var (own, other) = Both("plot(request.security({0}, \"60\", " + expression + args + "), \"x\")",
                quarters, "15", 15, new() { ["60"] = hours });
            Assert.Equal(own, other);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(", lookahead = barmerge.lookahead_on")]
    public void Heikin_Ashi_on_another_symbol_matches_the_charts_own(string args)
    {
        var quarters = Bars(13, 15 * Minute).Select((b, i) => new PineBar(b.Time, i * 3 % 7, i * 3 % 7 + 4, i % 5 - 1, i * 2 % 9, 1)).ToList();
        var hours = Join(quarters, 60 * Minute);
        var (own, other) = Both("plot(request.security(ticker.heikinashi({0}), \"60\", close" + args + "), \"x\")",
            quarters, "15", 15, new() { ["60"] = hours });
        Assert.Equal(own, other);
        var (plain, _) = Both("plot(request.security({0}, \"60\", close" + args + "), \"x\")",
            quarters, "15", 15, new() { ["60"] = hours });
        Assert.NotEqual(plain, other);
    }

    [Fact]
    public void Another_chart_type_on_another_symbol_is_refused()
    {
        var runner = Create($"plot(request.security(ticker.renko(\"{Other}\", \"ATR\", 10), \"60\", close), \"x\")",
            Options("15", 15, Serve(new())));
        runner.RunHistory(Bars(4, 15 * Minute));
        Stopped("request.security asked for Renko bars. Of the other chart types, only Heikin Ashi is supported so far.", runner);
    }

    // A crypto symbol trades around the clock, so its sessions are one; a stock's extended session is not
    // its venue's.
    [Fact]
    public void A_session_other_than_the_venues_is_refused_for_a_stock_only()
    {
        var quarters = Bars(4, 15 * Minute);
        const string body = "plot(request.security(ticker.new(\"BINANCE\", \"ETHUSDT\", session.extended), \"15\", close), \"x\")";
        var crypto = Run(body, quarters, Options("15", 15, Serve(new() { ["15"] = quarters })));
        Assert.Equal(Text(0, 1, 2, 3), Values(crypto));

        var stock = Create(body, Options("15", 15,
            Serve(new() { ["15"] = quarters }, new PineSymbolInfo { TickerId = Other, Type = "stock" })));
        stock.RunHistory(quarters);
        Stopped("request.security asked for the extended session. Only the venue's own session is supported so far.", stock);
    }

    [Fact]
    public void The_charts_own_timeframe_matches_the_charts_own()
    {
        var quarters = Bars(9, 15 * Minute);
        var (own, other) = Both("plot(request.security({0}, \"\", ta.sma(close, 3)), \"x\")",
            quarters, "15", 15, new() { ["15"] = quarters });
        Assert.Equal(own, other);
        Assert.Equal(Text(N, N, 1, 2, 3, 4, 5, 6, 7), other);
    }

    [Fact]
    public void A_lower_timeframe_matches_the_charts_own()
    {
        var fives = Bars(12, 5 * Minute);
        var quarters = Join(fives, 15 * Minute);
        const string body = "a = request.security_lower_tf({0}, \"5\", close)\n" +
                            "plot(array.size(a) > 0 ? array.get(a, 0) + 100 * array.size(a) : na, \"x\")";
        var (own, other) = Both(body, quarters, "15", 15, new() { ["5"] = fives }, tf => tf == "5" ? fives : null);
        Assert.Equal(own, other);
        Assert.Equal(Text(300, 303, 306, 309), other);

        var (ownSecurity, otherSecurity) = Both("plot(request.security({0}, \"5\", close), \"x\")",
            quarters, "15", 15, new() { ["5"] = fives }, tf => tf == "5" ? fives : null);
        Assert.Equal(ownSecurity, otherSecurity);
    }

    [Fact]
    public void A_daily_request_matches_the_charts_own_built_from_its_six_hour_bars()
    {
        var sixes = Bars(14, 360 * Minute);
        var days = Join(sixes, Day);
        foreach (string args in new[] { "", ", lookahead = barmerge.lookahead_on" })
        {
            var (own, other) = Both("plot(request.security({0}, \"D\", close" + args + "), \"x\")",
                sixes, "360", 360, new() { ["D"] = days });
            Assert.Equal(own, other);
        }
    }

    // A stock on a crypto chart: no weekend bars. Each chart day shows the newest stock day finished by
    // its close, so Saturday and Sunday keep Friday's.
    [Fact]
    public void A_symbol_that_skips_days_is_matched_by_time()
    {
        var chartDays = Bars(10, Day);
        var weekdays = chartDays.Where(b => (b.Time - Start) / Day % 7 < 5).Select(b => Bar(b.Time, 100 + b.Close)).ToList();
        var runner = Run($"plot(request.security(\"{Other}\", \"D\", close), \"x\")", chartDays,
            Options("D", 1, Serve(new() { ["D"] = weekdays })));
        Assert.Equal(Text(100, 101, 102, 103, 104, 104, 104, 107, 108, 109), Values(runner));
    }

    // A venue's daily bars open at 05:00 UTC, then at 04:00 after a clock change: the first day is
    // finished when the next one opens, 23 hours on, not a full day after it opened.
    [Fact]
    public void A_day_shortened_by_a_clock_change_is_finished_when_the_next_one_opens()
    {
        var hours = Bars(40, 60 * Minute);
        var days = new List<PineBar> { Bar(Start + 5 * 60 * Minute, 100), Bar(Start + 28 * 60 * Minute, 101) };
        var runner = Run($"plot(request.security(\"{Other}\", \"D\", close), \"x\")", hours,
            Options("60", 60, Serve(new() { ["D"] = days })));
        var values = Values(runner);
        Assert.Equal("na", values[26]);
        Assert.Equal("100", values[27]);
    }

    // The newest monthly bar has no next one to end it: January ends after 31 days, not 30.
    [Fact]
    public void The_newest_month_ends_with_the_calendar_month()
    {
        var days = Bars(33, Day);
        var runner = Run($"plot(request.security(\"{Other}\", \"M\", close), \"x\")", days,
            Options("D", 1, Serve(new() { ["M"] = new List<PineBar> { Bar(Start, 7) } })));
        var values = Values(runner);
        Assert.Equal("na", values[29]);
        Assert.Equal("7", values[30]);
    }

    [Fact]
    public void Live_bars_show_the_other_symbols_forming_hour()
    {
        var quarters = Bars(4, 15 * Minute);
        var hours = new List<PineBar> { Join(quarters, 60 * Minute)[0] };
        var runner = Run($"plot(request.security(\"{Other}\", \"60\", close), \"x\")", quarters,
            Options("15", 15, Serve(new() { ["60"] = hours })));
        Assert.Equal("3", Values(runner)[3]);

        long t = Start + 60 * Minute;
        // The venue's hour has started; the chart's quarter inside it is forming.
        hours.Add(Bar(t, 40));
        runner.UpdateForming(Bar(t, 7));
        Assert.Equal("40", Values(runner)[4]);
        hours[1] = Bar(t, 41);
        runner.UpdateForming(Bar(t, 8));
        Assert.Equal("41", Values(runner)[4]);
        runner.CloseBar(Bar(t, 8));
        hours[1] = Bar(t, 42);
        runner.UpdateForming(Bar(t + 15 * Minute, 9));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal("42", Values(runner)[5]);
    }

    // Found 2026-12-26 (part 4): a live bar of another symbol that ends with the chart's bar, at the chart's
    // timeframe or the last chart bar of a higher one, was taken as finished on its first update and kept.
    [Theory]
    [InlineData("15")]
    [InlineData("60")]
    public void A_live_bar_ending_with_the_charts_keeps_changing_until_the_chart_bar_closes(string timeframe)
    {
        var quarters = Bars(4, 15 * Minute);
        var theirs = new List<PineBar>(timeframe == "15" ? quarters.Take(3) : Array.Empty<PineBar>());
        var runner = Run($"plot(request.security(\"{Other}\", \"{timeframe}\", close), \"x\")\n" +
                         $"plot(request.security(\"{Other}\", \"{timeframe}\", close, gaps = barmerge.gaps_on), \"gaps\")",
            quarters.Take(3).ToList(),
            Options("15", 15, Serve(new() { [timeframe] = theirs })));

        // The chart's fourth quarter forms; the other symbol's bar holding it ends when it does.
        long open = Start + (timeframe == "15" ? 3 * 15 * Minute : 0);
        theirs.Add(Bar(open, 40));
        runner.UpdateForming(Bar(Start + 45 * Minute, 7));
        Assert.Equal("40", Values(runner)[3]);
        theirs[^1] = Bar(open, 41);
        runner.UpdateForming(Bar(Start + 45 * Minute, 8));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal("41", Values(runner)[3]);

        // It closes with the chart's bar, and the next chart bar reads it finished.
        theirs[^1] = Bar(open, 42);
        runner.CloseBar(Bar(Start + 45 * Minute, 8));
        runner.UpdateForming(Bar(Start + 60 * Minute, 9));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal("42", Values(runner)[3]);
        Assert.Equal("42", Values(runner)[4]);
        // With gaps on, the value comes on the chart bar its bar closed with, and not again on the next.
        Assert.Equal("42", Values(runner, "gaps")[3]);
        Assert.Equal("na", Values(runner, "gaps")[4]);
    }

    [Fact]
    public void Syminfo_inside_the_expression_is_the_other_symbols()
    {
        var quarters = Bars(4, 15 * Minute);
        var info = new PineSymbolInfo { TickerId = Other, Prefix = "BINANCE", Ticker = "ETHUSDT", Currency = "USDT", Type = "crypto" };
        var runner = Run(
            $"plot(request.security(\"{Other}\", \"15\", syminfo.ticker == \"ETHUSDT\" ? 1 : 0), \"x\")\n" +
            "plot(syminfo.ticker == \"BTCUSDT\" ? 1 : 0, \"chart\")",
            quarters, Options("15", 15, Serve(new() { ["15"] = quarters }, info)) with
            {
                SymbolInfo = new PineSymbolInfo { TickerId = "MEXC:BTCUSDT", Prefix = "MEXC", Ticker = "BTCUSDT", Type = "crypto" },
            });
        Assert.Equal(Text(1, 1, 1, 1), Values(runner));
        Assert.Equal(Text(1, 1, 1, 1), Values(runner, "chart"));
    }

    [Fact]
    public void While_the_host_is_still_looking_the_value_is_na_and_the_symbol_is_named()
    {
        var quarters = Bars(4, 15 * Minute);
        var runner = Run($"plot(request.security(\"{Other}\", \"60\", close), \"x\")", quarters,
            Options("15", 15, (_, _) => PineSymbolAnswer.Pending));
        Assert.Equal(Text(N, N, N, N), Values(runner));
        Assert.Equal(new[] { Other }, runner.MissingSymbols);

        var lower = Run($"a = request.security_lower_tf(\"{Other}\", \"5\", close)\nplot(array.size(a), \"x\")", quarters,
            Options("15", 15, (_, _) => PineSymbolAnswer.Pending));
        Assert.Equal(Text(0, 0, 0, 0), Values(lower));
        Assert.Equal(new[] { Other }, lower.MissingSymbols);
    }

    [Fact]
    public void A_symbol_no_venue_lists_stops_the_script_with_the_hosts_reason()
    {
        var runner = Create($"plot(request.security(\"{Other}\", \"60\", close), \"x\")",
            Options("15", 15, (_, _) => new PineSymbolAnswer(PineSymbolStatus.NotListed,
                Message: "No connected venue lists ETHUSDT: looked on MEXC.")));
        runner.RunHistory(Bars(4, 15 * Minute));
        Stopped("request.security asked for BINANCE:ETHUSDT. No connected venue lists ETHUSDT: looked on MEXC.", runner);
    }

    [Fact]
    public void The_reason_follows_the_function_that_asked()
    {
        var runner = Create($"a = request.security_lower_tf(\"{Other}\", \"5\", close)\nplot(array.size(a), \"x\")",
            Options("15", 15, (_, _) => new PineSymbolAnswer(PineSymbolStatus.NotListed, Message: "Looked nowhere.")));
        runner.RunHistory(Bars(4, 15 * Minute));
        Stopped("request.security_lower_tf asked for BINANCE:ETHUSDT. Looked nowhere.", runner);
    }

    [Fact]
    public void Without_a_chart_to_look_from_another_symbol_stops_the_script()
    {
        var runner = Create($"plot(request.security(\"{Other}\", \"60\", close), \"x\")", Options("15", 15));
        runner.RunHistory(Bars(4, 15 * Minute));
        Stopped("request.security asked for BINANCE:ETHUSDT, another symbol. Other symbols are read only on a chart.", runner);
    }

    [Fact]
    public void A_currency_with_no_pair_to_convert_with_stops_the_script()
    {
        var quarters = Bars(4, 15 * Minute);
        var runner = Create($"plot(request.security(\"{Other}\", \"15\", close, currency = currency.EUR), \"x\")",
            Options("15", 15, Serve(new() { ["15"] = quarters })));
        runner.RunHistory(quarters);
        Stopped("request.security asked for BINANCE:ETHUSDT in EUR. No connected venue lists a pair for USDT and EUR " +
                "to convert with. Connect a venue that has one, or leave the currency out.", runner);

        // Its own quote, or currency.NONE, needs nothing.
        foreach (string currency in new[] { "currency.USDT", "currency.NONE" })
        {
            var same = Run($"plot(request.security(\"{Other}\", \"15\", close, currency = {currency}), \"x\")", quarters,
                Options("15", 15, Serve(new() { ["15"] = quarters })));
            Assert.Equal(Text(0, 1, 2, 3), Values(same));
        }
    }

    [Fact]
    public void A_higher_timeframe_than_the_chart_for_security_lower_tf_is_refused()
    {
        var runner = Create($"a = request.security_lower_tf(\"{Other}\", \"60\", close)\nplot(array.size(a), \"x\")",
            Options("15", 15, Serve(new())));
        runner.RunHistory(Bars(4, 15 * Minute));
        Stopped("request.security_lower_tf asked for the 60 timeframe, above the chart's 15. " +
                     "It reads the chart's timeframe or a lower one.", runner);
    }
}
