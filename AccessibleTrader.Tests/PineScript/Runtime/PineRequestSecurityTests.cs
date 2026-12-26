using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests;

// request.security, first part: the chart's own symbol at its own or a higher timeframe, built from
// the chart's bars. The expected values follow TradingView's documented history rules: lookahead off
// shows a higher-timeframe bar's value on the last chart bar inside it and the bar before on the
// others; lookahead on shows the finished bar on every chart bar inside it.
public class PineRequestSecurityTests
{
    // Monday 2024-01-01 00:00 UTC.
    private const long Start = 1_704_067_200_000;
    private const long Minute = 60_000;

    private static List<PineBar> Bars(int count, long periodMs, long start = Start)
    {
        var bars = new List<PineBar>();
        for (int i = 0; i < count; i++)
            bars.Add(Bar(start + i * periodMs, i));
        return bars;
    }

    private static PineBar Bar(long time, double close, double volume = 1) =>
        new(time, close, close + 2, close - 1, close, volume);

    private static PineRuntimeOptions Options(string timeframe, int multiplier) =>
        new() { TimeframePeriod = timeframe, TimeframeMultiplier = multiplier };

    private static PineRunner Run(string body, List<PineBar> bars, string timeframe = "15", int multiplier = 15,
        PineRuntimeOptions? options = null)
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\n" + body, options ?? Options(timeframe, multiplier));
        runner.RunHistory(bars);
        Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static double[] Values(PineRunner runner, string title = "x") =>
        PineRuntimeTestSupport.Plot(runner, title).ToArray();

    private static void Same(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")),
            actual.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")));

    private const double N = double.NaN;

    [Fact]
    public void LookaheadOffShowsTheHourOnItsLastQuarterAndTheHourBeforeElsewhere()
    {
        var runner = Run("plot(request.security(syminfo.tickerid, \"60\", close), \"x\")", Bars(8, 15 * Minute));
        Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
    }

    // The hourly runner works the expression out on every hour although the branch around the call
    // is false there, as TradingView does.
    [Fact]
    public void ACallInABranchTheHigherBarsSkipStillWorksItsExpressionOutOnEveryOne()
    {
        var runner = Run(
            "ok = timeframe.period == \"15\"\n" +
            "plot(ok ? request.security(syminfo.tickerid, \"60\", ta.cum(close)) : na, \"x\")",
            Bars(8, 15 * Minute));
        Same(new[] { N, N, N, 3, 3, 3, 3, 10 }, Values(runner));
    }

    [Fact]
    public void LookaheadOnShowsTheFinishedHourOnEveryQuarterInsideIt()
    {
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"60\", close, lookahead = barmerge.lookahead_on), \"x\")",
            Bars(8, 15 * Minute));
        Same(new[] { 3.0, 3, 3, 3, 7, 7, 7, 7 }, Values(runner));
    }

    [Fact]
    public void GapsOnLeavesNaWhereNoNewHourShows()
    {
        var off = Run("plot(request.security(syminfo.tickerid, \"60\", close, barmerge.gaps_on), \"x\")",
            Bars(8, 15 * Minute));
        Same(new[] { N, N, N, 3, N, N, N, 7 }, Values(off));
        var on = Run(
            "plot(request.security(syminfo.tickerid, \"60\", close, barmerge.gaps_on, barmerge.lookahead_on), \"x\")",
            Bars(8, 15 * Minute));
        Same(new[] { 3.0, N, N, N, 7, N, N, N }, Values(on));
    }

    [Fact]
    public void TheHourStillFormingAtTheEndOfHistoryIsReadByLookaheadOnOnly()
    {
        var off = Run("plot(request.security(syminfo.tickerid, \"60\", close), \"x\")", Bars(6, 15 * Minute));
        Same(new[] { N, N, N, 3, 3, 3 }, Values(off));
        var on = Run(
            "plot(request.security(syminfo.tickerid, \"60\", close, lookahead = barmerge.lookahead_on), \"x\")",
            Bars(6, 15 * Minute));
        Same(new[] { 3.0, 3, 3, 3, 5, 5 }, Values(on));
    }

    [Fact]
    public void TheHourIsBuiltFromItsQuarters()
    {
        var bars = Bars(4, 15 * Minute).Select((b, i) => b with { Volume = 10 + i }).ToList();
        var runner = Run(
            "[o, h, l, c, v, t] = request.security(syminfo.tickerid, \"60\", [open, high, low, close, volume, time])\n" +
            "plot(o, \"o\")\nplot(h, \"h\")\nplot(l, \"l\")\nplot(c, \"c\")\nplot(v, \"v\")\nplot(t, \"t\")", bars);
        Assert.Equal(0, Values(runner, "o")[3]);
        Assert.Equal(5, Values(runner, "h")[3]);
        Assert.Equal(-1, Values(runner, "l")[3]);
        Assert.Equal(3, Values(runner, "c")[3]);
        Assert.Equal(46, Values(runner, "v")[3]);
        Assert.Equal(Start, Values(runner, "t")[3]);
        Assert.True(double.IsNaN(Values(runner, "c")[2]));
    }

    [Fact]
    public void TheExpressionKeepsItsHistoryAtTheHigherTimeframe()
    {
        // Hourly closes 3, 7, 11: the 2-hour average on the third hour is (7 + 11) / 2.
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"60\", ta.sma(close, 2)), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", close[1]), \"prev\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", bar_index), \"bi\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", timeframe.period == \"60\" ? 1 : 0), \"tf\")",
            Bars(12, 15 * Minute));
        Assert.Equal(9, Values(runner)[11]);
        Assert.Equal(7, Values(runner, "prev")[11]);
        Assert.Equal(2, Values(runner, "bi")[11]);
        Assert.Equal(1, Values(runner, "tf")[11]);
    }

    [Fact]
    public void TheChartsOwnTimeframeOrNoneIsWorkedOutOnTheChart()
    {
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"15\", close), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, timeframe.period, close * 2), \"y\")\n" +
            "plot(request.security(syminfo.tickerid, \"\", close * 3), \"z\")\n" +
            "tf = input.timeframe(\"\", \"Timeframe\")\n" +
            "plot(request.security(syminfo.tickerid, tf, close * 4), \"w\")",
            Bars(3, 15 * Minute));
        Same(new[] { 0.0, 1, 2 }, Values(runner));
        Same(new[] { 0.0, 2, 4 }, Values(runner, "y"));
        Same(new[] { 0.0, 3, 6 }, Values(runner, "z"));
        Same(new[] { 0.0, 4, 8 }, Values(runner, "w"));
    }

    [Fact]
    public void AnInputTimeframeChangedInSettingsIsUsed()
    {
        var options = Options("15", 15) with
        {
            InputOverrides = new Dictionary<string, object?> { ["Timeframe"] = "60" },
        };
        var runner = Run(
            "tf = input.timeframe(\"\", \"Timeframe\")\n" +
            "plot(request.security(syminfo.tickerid, tf, close), \"x\")",
            Bars(8, 15 * Minute), options: options);
        Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
    }

    [Fact]
    public void HistoryGivenInTwoPartsMatchesHistoryGivenAtOnce()
    {
        string body = "plot(request.security(syminfo.tickerid, \"60\", close), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", close, lookahead = barmerge.lookahead_on), \"y\")";
        var whole = Run(body, Bars(12, 15 * Minute));
        var bars = Bars(12, 15 * Minute);
        var parts = Run(body, bars.Take(6).ToList());
        parts.RunHistory(bars.Skip(6).ToList());
        Assert.True(parts.Error is null, parts.Error?.Message);
        Same(Values(whole), Values(parts));
        // With lookahead on, bars 4 and 5 were worked out while their hour was still forming.
        Same(new[] { 3.0, 3, 3, 3, 5, 5, 7, 7, 11, 11, 11, 11 }, Values(parts, "y"));
    }

    [Fact]
    public void LiveBarsShowTheFormingHourAndTheHourClosesWhenTheNextStarts()
    {
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"60\", close), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", close[1]), \"prev\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", volume), \"v\")",
            Bars(4, 15 * Minute));
        long t = Start + 4 * 15 * Minute;

        runner.UpdateForming(Bar(t, 40, volume: 5));
        runner.UpdateForming(Bar(t, 41, volume: 6));
        Assert.Equal(41, Values(runner)[4]);
        Assert.Equal(3, Values(runner, "prev")[4]);
        // The same live bar run twice is taken in once.
        Assert.Equal(6, Values(runner, "v")[4]);
        runner.CloseBar(Bar(t, 42, volume: 7));
        Assert.Equal(42, Values(runner)[4]);

        runner.UpdateForming(Bar(t + 15 * Minute, 50, volume: 1));
        Assert.Equal(50, Values(runner)[5]);
        Assert.Equal(8, Values(runner, "v")[5]);
        runner.CloseBar(Bar(t + 15 * Minute, 51, volume: 1));
        runner.CloseBar(Bar(t + 30 * Minute, 52, volume: 1));
        runner.CloseBar(Bar(t + 45 * Minute, 53, volume: 1));
        Assert.Equal(53, Values(runner)[7]);

        // The next hour: the last one is now finished, so close[1] at the hour reads it.
        runner.UpdateForming(Bar(t + 60 * Minute, 60, volume: 1));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(60, Values(runner)[8]);
        Assert.Equal(53, Values(runner, "prev")[8]);
        Assert.Equal(1, Values(runner, "v")[8]);
    }

    [Fact]
    public void HigherTimeframeBarsBuiltFromHistoryAreHistory()
    {
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"60\", barstate.ishistory ? 1 : 0, lookahead = barmerge.lookahead_on), \"x\")",
            Bars(8, 15 * Minute));
        Same([1, 1, 1, 1, 1, 1, 1, 1], Values(runner));
    }

    [Fact]
    public void AnHourWhoseLastBarsNeverCameClosesWhenTheNextHourStarts()
    {
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"60\", close[1]), \"prev\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", volume), \"v\")",
            Bars(4, 15 * Minute));
        long t = Start + 4 * 15 * Minute;
        runner.CloseBar(Bar(t, 40, volume: 5));
        runner.CloseBar(Bar(t + 15 * Minute, 41, volume: 6));
        // No bars at :30 or :45, so nothing has finished the hour by its time.
        runner.UpdateForming(Bar(t + 60 * Minute, 60, volume: 2));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(41, Values(runner, "prev")[6]);
        Assert.Equal(2, Values(runner, "v")[6]);
    }

    [Fact]
    public void ALiveBarThatStartsANewHourAfterHistoryClosesTheOldOne()
    {
        // History ends part way through the first hour.
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"60\", close), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", close[1]), \"prev\")",
            Bars(2, 15 * Minute));
        runner.UpdateForming(Bar(Start + 30 * Minute, 2));
        Assert.Equal(2, Values(runner)[2]);
        runner.CloseBar(Bar(Start + 30 * Minute, 2));
        runner.CloseBar(Bar(Start + 45 * Minute, 3));
        runner.UpdateForming(Bar(Start + 60 * Minute, 4));
        Assert.Equal(4, Values(runner)[4]);
        Assert.Equal(3, Values(runner, "prev")[4]);
    }

    [Fact]
    public void DaysWeeksAndMonthsFollowTheCalendar()
    {
        var hours = Run("plot(request.security(syminfo.tickerid, \"D\", close), \"x\")",
            Bars(48, 60 * Minute), "60", 60);
        var day = Values(hours);
        Assert.True(double.IsNaN(day[22]));
        Assert.Equal(23, day[23]);
        Assert.Equal(23, day[46]);
        Assert.Equal(47, day[47]);

        // 2024-01-01 is a Monday: the first week is days 0 to 6.
        var days = Run(
            "plot(request.security(syminfo.tickerid, \"W\", close, lookahead = barmerge.lookahead_on), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"M\", close), \"m\")",
            Bars(40, 1440 * Minute), "D", 1);
        var week = Values(days);
        Assert.Equal(6, week[0]);
        Assert.Equal(6, week[6]);
        Assert.Equal(13, week[7]);
        var month = Values(days, "m");
        Assert.True(double.IsNaN(month[29]));
        Assert.Equal(30, month[30]);
        Assert.Equal(30, month[39]);
    }

    [Fact]
    public void AMonthOnADailyChartIsStampedWithItsFirstBarsOpen()
    {
        // A stock's daily bars open at 09:30 New York (14:30 UTC); the month takes that time, not midnight.
        long open = Start + 24 * 60 * Minute + 870 * Minute;
        var bars = Bars(40, 24 * 60 * Minute, open);
        var options = Options("D", 1) with { TimeZone = "America/New_York" };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"M\", time, lookahead = barmerge.lookahead_on), \"x\")",
            bars, options: options);
        int february = bars.FindIndex(b => DateTimeOffset.FromUnixTimeMilliseconds(b.Time).Month == 2);
        Assert.Equal(bars[0].Time, Values(runner)[0]);
        Assert.Equal(bars[february].Time, Values(runner)[february]);
    }

    [Fact]
    public void TheSymbolCanBeNamedAnyWayTheChartKnowsIt()
    {
        var options = Options("15", 15) with
        {
            SymbolInfo = new PineSymbolInfo { TickerId = "MEXC:BTCUSDT", Ticker = "BTCUSDT", Prefix = "MEXC" },
        };
        var runner = Run(
            "plot(request.security(\"BTC/USDT\", \"60\", close, lookahead = barmerge.lookahead_on), \"x\")\n" +
            "plot(request.security(\"mexc:btcusdt\", \"60\", close, lookahead = barmerge.lookahead_on), \"y\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", close, lookahead = barmerge.lookahead_on), \"z\")",
            Bars(4, 15 * Minute), options: options);
        Assert.Equal(3, Values(runner)[0]);
        Assert.Equal(3, Values(runner, "y")[0]);
        Assert.Equal(3, Values(runner, "z")[0]);
    }

    [Theory]
    [InlineData("syminfo.tickerid, \"5\", close", "Lower timeframes are not available here")]
    [InlineData("\"NASDAQ:AAPL\", \"60\", close", "another symbol")]
    [InlineData("syminfo.tickerid, \"1T\", close", "cannot use \"1T\" as a timeframe")]
    [InlineData("syminfo.tickerid, \"banana\", close", "cannot use \"banana\" as a timeframe")]
    [InlineData("syminfo.tickerid, \"60\", close, currency = \"EUR\"", "Converting currencies reads rates from the venues, so it works only on a chart")]
    public void WhatCannotBeAnsweredStopsTheScriptAndSaysWhy(string args, string message)
    {
        var options = Options("15", 15) with
        {
            SymbolInfo = new PineSymbolInfo { TickerId = "MEXC:BTCUSDT", Ticker = "BTCUSDT", Currency = "USDT" },
        };
        var runner = PineRuntimeTestSupport.CreateRunner(
            $"//@version=6\nindicator(\"t\")\nplot(request.security({args}), \"x\")", options);
        runner.RunHistory(Bars(4, 15 * Minute));
        Assert.NotNull(runner.Error);
        Assert.Contains(message, runner.Error!.Message);
        Assert.Equal(3, runner.Error.Line);
    }

    // currency.NONE is TradingView's "no conversion", and a request in the chart's own currency
    // converts nothing; both stopped the script until 2026-12-26 ("NONE" read as a currency).
    [Theory]
    [InlineData("currency = currency.NONE")]
    [InlineData("currency = syminfo.currency")]
    [InlineData("currency = \"usdt\"")]
    [InlineData("currency = \"\"")]
    public void NoConversionOrTheChartsOwnCurrencyRunsAsAPlainRequest(string currency)
    {
        var options = Options("15", 15) with
        {
            SymbolInfo = new PineSymbolInfo { TickerId = "MEXC:BTCUSDT", Ticker = "BTCUSDT", Currency = "USDT" },
        };
        var runner = Run($"plot(request.security(syminfo.tickerid, \"60\", close, {currency}), \"x\")",
            Bars(8, 15 * Minute), options: options);
        Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
    }

    [Fact]
    public void NoConversionRunsWhenTheChartsCurrencyIsNotKnown()
    {
        var runner = Run("plot(request.security(syminfo.tickerid, \"60\", close, currency = currency.NONE), \"x\")",
            Bars(8, 15 * Minute));
        Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
    }

    [Fact]
    public void TheProbeWorksOutWhatTheChartCannotAnswerOnTheChart()
    {
        var options = Options("15", 15) with { RequestsInline = true };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"5\", close), \"x\")\n" +
            "plot(request.security(\"NASDAQ:AAPL\", \"60\", close + 1), \"y\")",
            Bars(3, 15 * Minute), options: options);
        Same(new[] { 0.0, 1, 2 }, Values(runner));
        Same(new[] { 1.0, 2, 3 }, Values(runner, "y"));
    }

    [Fact]
    public void ARequestInsideARequestIsNa()
    {
        var runner = Run(
            "f() => request.security(syminfo.tickerid, \"240\", close, lookahead = barmerge.lookahead_on)\n" +
            "plot(request.security(syminfo.tickerid, \"60\", f(), lookahead = barmerge.lookahead_on), \"x\")",
            Bars(4, 15 * Minute));
        Assert.All(Values(runner), v => Assert.True(double.IsNaN(v)));
    }

    // Each hour works the expression out once: the call that ran is not worked out again after the
    // bar, so a function's var counts one per hour.
    [Fact]
    public void ARequestThatRanIsNotWorkedOutAgainAfterTheBar()
    {
        var runner = Run(
            "f() =>\n    var int c = 0\n    c += 1\n    c\nplot(request.security(syminfo.tickerid, \"60\", f(), lookahead = barmerge.lookahead_on), \"x\")",
            Bars(12, 15 * Minute));
        Same(new[] { 1.0, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3 }, Values(runner));
    }

    [Fact]
    public void ARequestInsideAnIfHasValuesForEveryHourEvenOnesWhereTheIfWasFalse()
    {
        // The hourly closes are 3, 7 and 11; on the first hour close > 5 is false, but TradingView works
        // the expression out on every hour all the same, so the chart's first bar inside the if (in the
        // second hour) shows the first hour's 3.
        var runner = Run(
            "v = 0.0\nif close > 5\n    v := request.security(syminfo.tickerid, \"60\", close)\nplot(v, \"x\")",
            Bars(12, 15 * Minute));
        Same(new[] { 0.0, 0, 0, 0, 0, 0, 3, 7, 7, 7, 7, 11 }, Values(runner));
    }

    // Checked against TradingView (request-branches-btcusd-1h): a request inside a function the if
    // calls is worked out on every hour too, as is a request at the chart's own timeframe in an if.
    [Fact]
    public void ARequestInAFunctionAnIfCallsHasValuesForEveryHour()
    {
        // The hours' closes are 3, 7, 11 and 15, so the running sums are 3, 10, 21 and 36. The hourly
        // runner calls f only on its even hours; the odd ones are worked out after the bar all the same.
        var runner = Run(
            "f() => request.security(syminfo.tickerid, \"60\", ta.cum(close), lookahead = barmerge.lookahead_on)\n" +
            "v = 0.0\nif bar_index % 2 == 0\n    v := f()\nplot(v, \"x\")",
            Bars(16, 15 * Minute));
        Same(new[] { 3.0, 0, 3, 0, 10, 0, 10, 0, 21, 0, 21, 0, 36, 0, 36, 0 }, Values(runner));
    }

    [Fact]
    public void ARequestAtTheChartsOwnTimeframeInAnIfIsWorkedOutOnEveryBar()
    {
        // close is the bar's number, so a 3-bar average is the bar before's number from bar 2 on, though
        // the if (and the function g) only reach the even bars.
        var runner = Run(
            "g() => request.security(syminfo.tickerid, timeframe.period, ta.sma(close, 3))\n" +
            "v = 0.0\nw = 0.0\nif bar_index % 2 == 0\n" +
            "    v := request.security(syminfo.tickerid, timeframe.period, ta.sma(close, 3))\n" +
            "    w := g()\nplot(v, \"x\")\nplot(w, \"y\")",
            Bars(8, 15 * Minute));
        Same(new[] { N, 0, 1, 0, 3, 0, 5, 0 }, Values(runner));
        Same(new[] { N, 0, 1, 0, 3, 0, 5, 0 }, Values(runner, "y"));
    }

    // Working out the skipped calls does not stop a script for a request it never reaches that is not
    // supported here: the chart's runner works out only those at its own timeframe.
    [Fact]
    public void AnUnsupportedRequestABranchNeverReachesDoesNotStopTheScript()
    {
        var runner = Run(
            "v = 0.0\nif close < 0\n    v := request.security(\"NASDAQ:AAPL\", \"60\", close)\n" +
            "    v += request.security(syminfo.tickerid, \"5\", close)\nplot(v, \"x\")",
            Bars(4, 15 * Minute));
        Same(new[] { 0.0, 0, 0, 0 }, Values(runner));
    }

    [Fact]
    public void AFailureAtTheHigherTimeframeNamesIt()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\n" +
            "a = array.new_float(0)\n" +
            "plot(request.security(syminfo.tickerid, \"60\", timeframe.period == \"60\" ? array.get(a, 0) : 0.0), \"x\")",
            Options("15", 15));
        runner.RunHistory(Bars(4, 15 * Minute));
        Assert.NotNull(runner.Error);
        Assert.Contains("request.security at the 60 timeframe", runner.Error!.Message);
    }

    [Fact]
    public void TwoCallsOfOneFunctionKeepTheirOwnValues()
    {
        var runner = Run(
            "f(src) => request.security(syminfo.tickerid, \"60\", src, lookahead = barmerge.lookahead_on)\n" +
            "plot(f(close), \"x\")\nplot(f(open + 100), \"y\")",
            Bars(4, 15 * Minute));
        Assert.Equal(3, Values(runner)[0]);
        Assert.Equal(100, Values(runner, "y")[0]);
    }

    [Fact]
    public void AStrategysOrdersArePlacedByTheChartOnly()
    {
        var ctx = new PineStrategyRuntimeOrderTests.RecordingContext();
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nstrategy(\"s\")\n" +
            "h = request.security(syminfo.tickerid, \"60\", close)\n" +
            "if bar_index == 5\n    strategy.entry(\"L\", strategy.long)\n" +
            "strategy.close_all()\n" +
            "plot(h, \"x\")",
            Options("15", 15));
        runner.AttachStrategyContext(ctx);
        runner.RunHistory(Bars(8, 15 * Minute));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Single(ctx.Calls.OfType<EntryOrder>());
        Assert.Equal(8, ctx.Calls.OfType<PineStrategyRuntimeOrderTests.RecordingContext.CloseAllCall>().Count());
        Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
    }

}
