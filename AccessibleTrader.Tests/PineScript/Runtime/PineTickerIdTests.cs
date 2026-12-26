using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// The ticker.* functions and the Heikin Ashi requests they make. The spellings are TradingView's, probed
// on BITSTAMP:BTCUSD on 2026-12-25; the Heikin Ashi values follow TradingView's formula, which the bank
// case ha-requests-btcusd-4h matched on all 6,540 bars.
public class PineTickerIdTests
{
    // Monday 2024-01-01 00:00 UTC.
    private const long Start = 1_704_067_200_000;
    private const long Minute = 60_000;

    private static readonly PineRuntimeOptions Crypto = new()
    {
        TimeframePeriod = "15",
        TimeframeMultiplier = 15,
        SymbolInfo = new PineSymbolInfo { TickerId = "BITSTAMP:BTCUSD", Type = "crypto" },
    };

    private static readonly PineRuntimeOptions Stock = Crypto with
    {
        TimeZone = "America/New_York",
        SymbolInfo = new PineSymbolInfo { TickerId = "NASDAQ:AAPL", Prefix = "NASDAQ", Ticker = "AAPL", Type = "stock" },
    };

    // Close i, open i, high i + 2, low i - 1.
    private static List<PineBar> Bars(int count) =>
        Enumerable.Range(0, count).Select(i => Bar(Start + i * 15 * Minute, i)).ToList();

    private static PineBar Bar(long time, double close, double? open = null) =>
        new(time, open ?? close, close + 2, close - 1, close, 1);

    private static PineRunner Run(string body, List<PineBar> bars, PineRuntimeOptions? options = null)
    {
        var runner = PineRuntimeTestSupport.CreateRunner("//@version=6\nindicator(\"t\")\n" + body, options ?? Crypto);
        runner.RunHistory(bars);
        Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static double[] Values(PineRunner runner, string title = "x") =>
        PineRuntimeTestSupport.Plot(runner, title).ToArray();

    [Theory]
    [InlineData("ticker.new(\"BITSTAMP\", \"BTCUSD\")", "BITSTAMP:BTCUSD")]
    [InlineData("ticker.new(\"BITSTAMP\", \"BTCUSD\", session.regular)", "BITSTAMP:BTCUSD")]
    [InlineData("ticker.new(\"BITSTAMP\", \"BTCUSD\", \"\")", "BITSTAMP:BTCUSD")]
    [InlineData("ticker.new(\"\", \"BTCUSD\")", ":BTCUSD")]
    [InlineData("ticker.new(\"BITSTAMP\", \"BTCUSD\", session.extended)",
        "={\"session\":\"extended\",\"symbol\":\"BITSTAMP:BTCUSD\"}")]
    [InlineData("ticker.new(\"BITSTAMP\", \"BTCUSD\", session.extended, adjustment.splits, backadjustment.on, settlement_as_close.on)",
        "={\"adjustment\":\"splits\",\"backadjustment\":\"default\",\"session\":\"extended\",\"settlement-as-close\":true,\"symbol\":\"BITSTAMP:BTCUSD\"}")]
    [InlineData("ticker.modify(syminfo.tickerid, backadjustment = backadjustment.off)", "BITSTAMP:BTCUSD")]
    [InlineData("ticker.modify(syminfo.tickerid, settlement_as_close = settlement_as_close.off)",
        "={\"settlement-as-close\":false,\"symbol\":\"BITSTAMP:BTCUSD\"}")]
    [InlineData("ticker.modify(syminfo.tickerid, adjustment = adjustment.none)",
        "={\"adjustment\":\"none\",\"symbol\":\"BITSTAMP:BTCUSD\"}")]
    [InlineData("ticker.modify(ticker.new(\"BITSTAMP\", \"BTCUSD\", backadjustment = backadjustment.on, settlement_as_close = settlement_as_close.on), backadjustment = backadjustment.inherit, settlement_as_close = settlement_as_close.inherit)",
        "={\"backadjustment\":\"default\",\"settlement-as-close\":true,\"symbol\":\"BITSTAMP:BTCUSD\"}")]
    [InlineData("ticker.heikinashi(syminfo.tickerid)",
        "={\"inputs\":{},\"symbol\":\"BITSTAMP:BTCUSD\",\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("ticker.heikinashi(ticker.new(\"BITSTAMP\", \"BTCUSD\", session.extended))",
        "={\"inputs\":{},\"symbol\":{\"session\":\"extended\",\"symbol\":\"BITSTAMP:BTCUSD\"},\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("ticker.modify(ticker.heikinashi(syminfo.tickerid), session.extended)",
        "={\"inputs\":{},\"symbol\":{\"session\":\"extended\",\"symbol\":\"BITSTAMP:BTCUSD\"},\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("ticker.modify(ticker.heikinashi(syminfo.tickerid), session.regular)",
        "={\"inputs\":{},\"symbol\":\"BITSTAMP:BTCUSD\",\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("ticker.heikinashi(ticker.heikinashi(syminfo.tickerid))",
        "={\"inputs\":{},\"symbol\":\"BITSTAMP:BTCUSD\",\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("ticker.heikinashi(\"BTCUSD\")",
        "={\"inputs\":{},\"symbol\":\"BTCUSD\",\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("ticker.standard(ticker.heikinashi(ticker.new(\"BITSTAMP\", \"BTCUSD\", session.extended)))", "BITSTAMP:BTCUSD")]
    [InlineData("ticker.standard()", "BITSTAMP:BTCUSD")]
    [InlineData("ticker.standard(\"BTCUSD\")", "BTCUSD")]
    [InlineData("ticker.inherit(syminfo.tickerid, \"NASDAQ:AAPL\")", "NASDAQ:AAPL")]
    [InlineData("ticker.inherit(ticker.heikinashi(syminfo.tickerid), \"NASDAQ:AAPL\")",
        "={\"inputs\":{},\"symbol\":\"NASDAQ:AAPL\",\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}")]
    [InlineData("syminfo.session", "regular")]
    [InlineData("adjustment.dividends", "dividends")]
    public void TickerIdsAreSpelledAsTradingViewSpellsThem(string expression, string expected)
    {
        // The expected text goes in single quotes, so its JSON needs no escaping in Pine.
        var runner = Run($"s = {expression}\nplot(s == '{expected}' ? 1 : 0, \"x\")\nplot(str.length(s), \"len\")",
            Bars(1));
        Assert.Equal(expected.Length, Values(runner, "len")[0]);
        Assert.Equal(1, Values(runner)[0]);
    }

    [Fact]
    public void AnIdReadBackGivesTheSameId()
    {
        string[] ids =
        {
            "BITSTAMP:BTCUSD",
            "={\"adjustment\":\"splits\",\"backadjustment\":\"default\",\"session\":\"extended\",\"settlement-as-close\":true,\"symbol\":\"BITSTAMP:BTCUSD\"}",
            "={\"inputs\":{},\"symbol\":{\"session\":\"extended\",\"symbol\":\"BITSTAMP:BTCUSD\"},\"type\":\"BarSetHeikenAshi@tv-basicstudies-60!\"}",
            "={\"inputs\":{\"style\":\"ATR\",\"param\":14},\"symbol\":\"BITSTAMP:BTCUSD\",\"type\":\"renko\"}",
        };
        foreach (string id in ids)
            Assert.Equal(id, PineTickerId.Parse(id).ToString());
        // Text that only looks like an id is a symbol.
        Assert.Equal("={not json", PineTickerId.Parse("={not json").Symbol);
    }

    [Fact]
    public void HeikinAshiAtTheChartsTimeframeIsBuiltFromEachBar()
    {
        var runner = Run(
            "[o, h, l, c, v] = request.security(ticker.heikinashi(syminfo.tickerid), timeframe.period, [open, high, low, close, volume])\n" +
            "plot(o, \"o\")\nplot(h, \"h\")\nplot(l, \"l\")\nplot(c, \"c\")\nplot(v, \"v\")",
            Bars(3));
        // Close is the average of each bar (i + 0.25); open starts at (open + close) / 2, then is the
        // midpoint of the last Heikin Ashi open and close.
        Assert.Equal(new[] { 0.25, 1.25, 2.25 }, Values(runner, "c"));
        Assert.Equal(new[] { 0, 0.125, 0.6875 }, Values(runner, "o"));
        Assert.Equal(new[] { 2.0, 3, 4 }, Values(runner, "h"));
        // Low takes in the Heikin Ashi open when it is lower than the bar's low.
        Assert.Equal(new[] { -1.0, 0, 0.6875 }, Values(runner, "l"));
        Assert.Equal(new[] { 1.0, 1, 1 }, Values(runner, "v"));
    }

    [Fact]
    public void HighAndLowTakeInTheHeikinAshiOpenAndClose()
    {
        // A bar that opens far above its range: its Heikin Ashi open (100 + 0) / 2 is above the high.
        var runner = Run(
            "[h, l] = request.security(ticker.heikinashi(syminfo.tickerid), timeframe.period, [high, low])\n" +
            "plot(h, \"h\")\nplot(l, \"l\")",
            new List<PineBar> { new(Start, 100, 2, -1, 0, 1) });
        Assert.Equal(50, Values(runner, "h")[0]);
        Assert.Equal(-1, Values(runner, "l")[0]);
    }

    [Fact]
    public void HeikinAshiAtAHigherTimeframeIsBuiltFromThatTimeframesBars()
    {
        // Hour 0: open 0, high 5, low -1, close 3. Hour 1: open 4, high 9, low 3, close 7.
        var runner = Run(
            "id = ticker.heikinashi(syminfo.tickerid)\n" +
            "plot(request.security(id, \"60\", close, lookahead = barmerge.lookahead_on), \"x\")\n" +
            "plot(request.security(id, \"60\", open, lookahead = barmerge.lookahead_on), \"o\")\n" +
            "plot(request.security(id, \"60\", close[1], lookahead = barmerge.lookahead_on), \"prev\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", close, lookahead = barmerge.lookahead_on), \"plain\")",
            Bars(8));
        Assert.Equal(new[] { 1.75, 1.75, 1.75, 1.75, 5.75, 5.75, 5.75, 5.75 }, Values(runner));
        Assert.Equal(new[] { 1.5, 1.5, 1.5, 1.5, 1.625, 1.625, 1.625, 1.625 }, Values(runner, "o"));
        Assert.Equal(1.75, Values(runner, "prev")[7]);
        // The plain request is not turned into Heikin Ashi by the one beside it.
        Assert.Equal(7, Values(runner, "plain")[7]);
    }

    [Fact]
    public void ALiveBarIsTurnedIntoHeikinAshiFromTheLastFinishedBar()
    {
        var runner = Run(
            "[o, c] = request.security(ticker.heikinashi(syminfo.tickerid), timeframe.period, [open, close])\n" +
            "plot(o, \"o\")\nplot(c, \"c\")",
            Bars(3));
        long t = Start + 3 * 15 * Minute;
        // The last finished bar's Heikin Ashi open 0.6875 and close 2.25 make every update's open.
        runner.UpdateForming(Bar(t, 10));
        runner.UpdateForming(Bar(t, 20));
        Assert.Equal((0.6875 + 2.25) / 2, Values(runner, "o")[3]);
        Assert.Equal(20.25, Values(runner, "c")[3]);
        runner.CloseBar(Bar(t, 30));
        Assert.Equal(30.25, Values(runner, "c")[3]);
        // The next bar's open comes from the bar as it closed, not from its updates.
        runner.UpdateForming(Bar(t + 15 * Minute, 31));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(((0.6875 + 2.25) / 2 + 30.25) / 2, Values(runner, "o")[4]);
    }

    [Fact]
    public void SessionsAndAdjustmentsChangeNothingOnAMarketThatNeverCloses()
    {
        var runner = Run(
            "id = ticker.new(syminfo.prefix, syminfo.ticker, session.extended, adjustment.dividends, backadjustment.on, settlement_as_close.on)\n" +
            "plot(request.security(id, \"60\", close, lookahead = barmerge.lookahead_on), \"x\")",
            Bars(4));
        Assert.Equal(3, Values(runner)[0]);
    }

    [Fact]
    public void SplitAdjustedPricesAreTheStockChartsOwn()
    {
        var runner = Run(
            "id = ticker.new(syminfo.prefix, syminfo.ticker, adjustment = adjustment.splits)\n" +
            "plot(request.security(id, timeframe.period, close), \"x\")",
            Bars(4), Stock);
        Assert.Equal(new[] { 0.0, 1, 2, 3 }, Values(runner));
    }

    [Theory]
    [InlineData("ticker.renko(syminfo.tickerid, \"ATR\", 10)", "Renko bars")]
    [InlineData("ticker.linebreak(syminfo.tickerid, 3)", "Line Break bars")]
    [InlineData("ticker.kagi(syminfo.tickerid, 3)", "Kagi bars")]
    [InlineData("ticker.pointfigure(syminfo.tickerid, \"hl\", \"ATR\", 14, 3)", "Point and Figure bars")]
    [InlineData("ticker.new(syminfo.prefix, syminfo.ticker, session.extended)", "the extended session")]
    [InlineData("ticker.modify(syminfo.tickerid, adjustment = adjustment.dividends)", "adjusted for dividends")]
    [InlineData("ticker.modify(syminfo.tickerid, adjustment = adjustment.none)", "no adjustment")]
    [InlineData("ticker.modify(syminfo.tickerid, backadjustment = backadjustment.on)", "back-adjusted")]
    [InlineData("ticker.heikinashi(\"NASDAQ:MSFT\")", "asked for NASDAQ:MSFT, another symbol")]
    public void WhatTheChartCannotGiveStopsTheScriptAndSaysWhy(string id, string message)
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            $"//@version=6\nindicator(\"t\")\nplot(request.security({id}, \"60\", close), \"x\")", Stock);
        runner.RunHistory(Bars(4));
        Assert.NotNull(runner.Error);
        Assert.Contains(message, runner.Error!.Message);
        Assert.DoesNotContain("={", runner.Error.Message);
    }

    [Fact]
    public void HeikinAshiAtALowerTimeframeIsBuiltFromThatTimeframesBars()
    {
        // Five-minute bars with close i, open i: Heikin Ashi close i + 0.25, open 0, 0.125, 0.6875, ...
        var fives = Enumerable.Range(0, 12).Select(i => Bar(Start + i * 5 * Minute, i)).ToList();
        var options = Crypto with { LowerBars = tf => tf == "5" ? fives : null };
        var runner = Run(
            "id = ticker.heikinashi(syminfo.tickerid)\n" +
            "plot(request.security(id, \"5\", close), \"x\")\n" +
            "plot(request.security(id, \"5\", open, lookahead = barmerge.lookahead_on), \"o\")",
            Bars(4), options);
        Assert.Equal(new[] { 2.25, 5.25, 8.25, 11.25 }, PineRuntimeTestSupport.Plot(runner, "x"));
        Assert.Equal(0, PineRuntimeTestSupport.Plot(runner, "o")[0]);
        Assert.Equal(1.46875, PineRuntimeTestSupport.Plot(runner, "o")[1]);
    }
}
