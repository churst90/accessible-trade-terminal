using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;
using static AccessibleTrader.Tests.PineStrategyRuntimeOrderTests;

namespace AccessibleTrader.Tests;

// The strategy statistics TradingView gives a script (netprofit_percent, avg_trade, max_drawdown_percent,
// the per-trade run-up and drawdown, default_entry_qty and the rest). Each formula here was checked
// against TradingView's own values on every bar of two probe scripts (2026-12-26; the probes and our
// runs on Bitstamp's bars are fixtures 06 and 07 in Fixtures/PineStrategyConformance).
public class PineStrategyStatisticsTests
{
    private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    // A context that also hands over the broker's statistics, as the strategy runner's does.
    private sealed class StatsContext : IStrategyContext, IStrategyStatisticsSource
    {
        public RecordingContext Inner { get; } = new();
        public StrategyStatistics Statistics { get; set; } = new(0, 0, 0, 0, 0, 0, 0);
        public double PositionSize => Inner.PositionSize;
        public double AveragePrice => Inner.AveragePrice;
        public double Equity => Inner.Equity;
        public double OpenProfit => Inner.OpenProfit;
        public int OpenTradeCount => Inner.OpenTradeCount;
        public IReadOnlyList<TradeInfo> OpenTrades => Inner.OpenTrades;
        public IReadOnlyList<TradeInfo> ClosedTrades => Inner.ClosedTrades;
        public StrategyProperties Properties => Inner.Properties;
        public void Entry(EntryOrder order) => Inner.Entry(order);
        public void Exit(ExitOrder order) => Inner.Exit(order);
        public void Close(CloseOrder order) => Inner.Close(order);
        public void Cancel(CancelOrder order) => Inner.Cancel(order);
        public void CloseAll(string? comment = null) => Inner.CloseAll(comment);
        public void SetRiskLimit(RiskLimit limit) => Inner.SetRiskLimit(limit);
    }

    private static PineRunner Run(string body, IStrategyContext context, double mintick = 0.01,
        Func<int, double>? close = null, PineSymbolInfo? symbol = null)
    {
        var bound = PineCompiler.Check("//@version=6\nstrategy(\"T\")\n" + body);
        Assert.True(bound.Diagnostics.Count == 0,
            string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}: {d.Code} {d.Message}")));
        var runner = PineRunner.Create(bound, new PineRuntimeOptions { MinTick = mintick, SymbolInfo = symbol });
        Assert.Empty(runner.Unsupported);
        runner.AttachStrategyContext(context);
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(1, close));
        return runner;
    }

    private static double Last(PineRunner runner, string title) =>
        runner.Plots.First(p => p.Title == title).Values[^1];

    [Fact]
    public void Percent_statistics_are_of_the_initial_capital_and_open_profit_of_the_equity()
    {
        var ctx = new RecordingContext { Equity = 10500, OpenProfit = 200 };
        ctx.ClosedTradesList.Add(new TradeInfo("a", OrderSide.Buy, 1, 100, T0, 110, T0, 800));
        ctx.ClosedTradesList.Add(new TradeInfo("b", OrderSide.Buy, 1, 100, T0, 90, T0, -300));
        var runner = Run("""
            plot(strategy.netprofit_percent, "np")
            plot(strategy.grossprofit_percent, "gp")
            plot(strategy.grossloss_percent, "gl")
            plot(strategy.openprofit_percent, "op")
            """, ctx);

        Assert.Equal(5, Last(runner, "np"), 9);
        Assert.Equal(8, Last(runner, "gp"), 9);
        Assert.Equal(3, Last(runner, "gl"), 9);
        Assert.Equal(200.0 / 10500 * 100, Last(runner, "op"), 9);
    }

    [Fact]
    public void Gross_loss_counts_the_entry_commissions_of_open_trades()
    {
        // TradingView's net profit has paid the open trades' entry commissions, and its gross loss
        // carries them, so that net = gross profit - gross loss.
        var ctx = new RecordingContext();
        ctx.ClosedTradesList.Add(new TradeInfo("b", OrderSide.Buy, 1, 100, T0, 90, T0, -5));
        ctx.OpenTradesList.Add(new TradeInfo("o", OrderSide.Buy, 1, 100, T0, Commission: 3));
        var runner = Run("""plot(strategy.grossloss, "gl")""", ctx);
        Assert.Equal(8, Last(runner, "gl"), 9);
    }

    [Fact]
    public void Averages_divide_by_their_own_trade_counts_and_are_na_without_trades()
    {
        var ctx = new RecordingContext { Equity = 10005 };
        ctx.ClosedTradesList.Add(new TradeInfo("a", OrderSide.Buy, 2, 100, T0, 110, T0, 18) { EntryCommission = 1 });
        ctx.ClosedTradesList.Add(new TradeInfo("b", OrderSide.Sell, 1, 50, T0, 63, T0, -13));
        var runner = Run("""
            plot(strategy.avg_trade, "t")
            plot(strategy.avg_trade_percent, "tp")
            plot(strategy.avg_winning_trade, "w")
            plot(strategy.avg_winning_trade_percent, "wp")
            plot(strategy.avg_losing_trade, "l")
            plot(strategy.avg_losing_trade_percent, "lp")
            """, ctx);

        double winPercent = 18.0 / 201 * 100, lossPercent = -13.0 / 50 * 100;
        Assert.Equal(2.5, Last(runner, "t"), 9);
        Assert.Equal((winPercent + lossPercent) / 2, Last(runner, "tp"), 9);
        Assert.Equal(18, Last(runner, "w"), 9);
        Assert.Equal(winPercent, Last(runner, "wp"), 9);
        Assert.Equal(13, Last(runner, "l"), 9);
        Assert.Equal(lossPercent, Last(runner, "lp"), 9);

        var none = Run("""
            plot(strategy.avg_trade, "t")
            plot(strategy.avg_losing_trade_percent, "lp")
            """, new RecordingContext());
        Assert.True(double.IsNaN(Last(none, "t")));
        Assert.True(double.IsNaN(Last(none, "lp")));
    }

    [Fact]
    public void Drawdown_runup_and_contracts_held_come_from_the_broker_statistics()
    {
        var ctx = new StatsContext { Statistics = new StrategyStatistics(1200, 11.5, 900, 8.25, 4, 3, 2) };
        ctx.Inner.Equity = 10000;
        var runner = Run("""
            plot(strategy.max_drawdown, "dd")
            plot(strategy.max_drawdown_percent, "ddp")
            plot(strategy.max_runup, "ru")
            plot(strategy.max_runup_percent, "rup")
            plot(strategy.max_contracts_held_all, "all")
            plot(strategy.max_contracts_held_long, "long")
            plot(strategy.max_contracts_held_short, "short")
            """, ctx);

        Assert.Equal(1200, Last(runner, "dd"));
        Assert.Equal(11.5, Last(runner, "ddp"));
        Assert.Equal(900, Last(runner, "ru"));
        Assert.Equal(8.25, Last(runner, "rup"));
        Assert.Equal(4, Last(runner, "all"));
        Assert.Equal(3, Last(runner, "long"));
        Assert.Equal(2, Last(runner, "short"));
    }

    [Fact]
    public void Without_broker_statistics_the_percent_and_held_values_are_na()
    {
        var runner = Run("""
            plot(strategy.max_drawdown_percent, "ddp")
            plot(strategy.max_contracts_held_all, "all")
            """, new RecordingContext());
        Assert.True(double.IsNaN(Last(runner, "ddp")));
        Assert.True(double.IsNaN(Last(runner, "all")));
    }

    [Fact]
    public void Trade_percents_are_of_the_cost_to_open_including_the_entry_commission()
    {
        var ctx = new RecordingContext();
        ctx.ClosedTradesList.Add(new TradeInfo("a", OrderSide.Buy, 2, 100, T0, 110, T0, 18, Commission: 2)
        {
            EntryCommission = 1, MaxRunup = 25, MaxDrawdown = 7,
        });
        var runner = Run("""
            plot(strategy.closedtrades.profit_percent(0), "pp")
            plot(strategy.closedtrades.max_runup(0), "ru")
            plot(strategy.closedtrades.max_runup_percent(0), "rup")
            plot(strategy.closedtrades.max_drawdown(0), "dd")
            plot(strategy.closedtrades.max_drawdown_percent(0), "ddp")
            plot(strategy.closedtrades.first_index, "first")
            """, ctx);

        Assert.Equal(18.0 / 201 * 100, Last(runner, "pp"), 9);
        Assert.Equal(25, Last(runner, "ru"));
        Assert.Equal(25.0 / 201 * 100, Last(runner, "rup"), 9);
        Assert.Equal(7, Last(runner, "dd"));
        Assert.Equal(7.0 / 201 * 100, Last(runner, "ddp"), 9);
        Assert.Equal(0, Last(runner, "first"));
    }

    [Fact]
    public void An_open_trade_percent_takes_off_the_exit_commission_at_the_close()
    {
        // One bar closing at 100. Long 2 from 90, entry commission 1, 1 percent commission:
        // (100 - 90) * 2 - 1 - 2 * 100 * 0.01 = 17, of a cost of 2 * 90 + 1 = 181.
        var ctx = new RecordingContext { Properties = new StrategyProperties(Capital: 10000, CommissionRate: 0.01) };
        ctx.OpenTradesList.Add(new TradeInfo("L", OrderSide.Buy, 2, 90, T0, Commission: 1) { EntryCommission = 1 });
        var runner = Run("""plot(strategy.opentrades.profit_percent(0), "pp")""", ctx);
        Assert.Equal(17.0 / 181 * 100, Last(runner, "pp"), 9);
    }

    [Fact]
    public void Under_tradingview_rules_an_open_trade_is_marked_at_the_close_on_the_tick()
    {
        // Close 100.4 on a 1 tick: marked at 100. Short 1 from 110, no commission: 10 of 110.
        var ctx = new RecordingContext { Properties = new StrategyProperties(Capital: 10000, FillRules: FillRules.TradingView) { Mintick = 1 } };
        ctx.OpenTradesList.Add(new TradeInfo("S", OrderSide.Sell, 1, 110, T0));
        var runner = Run("""plot(strategy.opentrades.profit_percent(0), "pp")""", ctx, mintick: 1, close: _ => 100.4);
        Assert.Equal(10.0 / 110 * 100, Last(runner, "pp"), 9);
    }

    [Fact]
    public void Missing_trades_give_zero_for_the_percents_and_excursions_but_na_for_profit()
    {
        var runner = Run("""
            plot(strategy.closedtrades.profit_percent(0), "cpp")
            plot(strategy.closedtrades.max_drawdown(3), "cdd")
            plot(strategy.opentrades.max_runup_percent(0), "orup")
            plot(strategy.opentrades.profit_percent(-1), "opp")
            plot(strategy.closedtrades.profit(0), "profit")
            """, new RecordingContext());

        Assert.Equal(0, Last(runner, "cpp"));
        Assert.Equal(0, Last(runner, "cdd"));
        Assert.Equal(0, Last(runner, "orup"));
        Assert.Equal(0, Last(runner, "opp"));
        Assert.True(double.IsNaN(Last(runner, "profit")));
    }

    [Fact]
    public void Capital_held_is_each_trade_at_its_side_margin_and_na_without_margins()
    {
        var ctx = new RecordingContext { Properties = new StrategyProperties(Capital: 10000) { MarginLong = 50, MarginShort = 100 } };
        ctx.OpenTradesList.Add(new TradeInfo("L", OrderSide.Buy, 2, 100, T0));
        ctx.OpenTradesList.Add(new TradeInfo("S", OrderSide.Sell, 1, 80, T0));
        var runner = Run("""plot(strategy.opentrades.capital_held, "held")""", ctx);
        Assert.Equal(2 * 100 * 0.5 + 80, Last(runner, "held"), 9);

        var none = new RecordingContext { Properties = new StrategyProperties(Capital: 10000) { MarginLong = 0, MarginShort = 0 } };
        none.OpenTradesList.Add(new TradeInfo("L", OrderSide.Buy, 2, 100, T0));
        Assert.True(double.IsNaN(Last(Run("""plot(strategy.opentrades.capital_held, "held")""", none), "held")));
    }

    [Fact]
    public void A_short_liquidation_price_rounds_up_to_the_tick_without_snapping()
    {
        // Equity 100, short 1 from 100.0002 at 100 percent margin: (100 + 100.0002) / 2 = 100.0001,
        // which TradingView gives as 101 on a 1 tick (probe s2 had 208163.0001 -> 208164).
        var ctx = new RecordingContext { Equity = 100, Properties = new StrategyProperties(Capital: 100) { Mintick = 1 } };
        ctx.OpenTradesList.Add(new TradeInfo("S", OrderSide.Sell, 1, 100.0002, T0));
        var runner = Run("""plot(strategy.margin_liquidation_price, "liq")""", ctx, mintick: 1);
        Assert.Equal(101, Last(runner, "liq"));
    }

    [Fact]
    public void A_long_liquidation_price_rounds_down_and_is_na_at_full_margin_or_when_flat()
    {
        // Equity 50, long 2 from 100 at 50 percent margin: (200 - 50) / (2 * 0.5) = 150.
        var half = new RecordingContext { Equity = 50, Properties = new StrategyProperties(Capital: 50) { Mintick = 1, MarginLong = 50 } };
        half.OpenTradesList.Add(new TradeInfo("L", OrderSide.Buy, 2, 100.3, T0));
        Assert.Equal(150, Last(Run("""plot(strategy.margin_liquidation_price, "liq")""", half, mintick: 1), "liq"));

        var full = new RecordingContext { Equity = 50, Properties = new StrategyProperties(Capital: 50) { Mintick = 1 } };
        full.OpenTradesList.Add(new TradeInfo("L", OrderSide.Buy, 2, 100, T0));
        Assert.True(double.IsNaN(Last(Run("""plot(strategy.margin_liquidation_price, "liq")""", full, mintick: 1), "liq")));

        Assert.True(double.IsNaN(Last(Run("""plot(strategy.margin_liquidation_price, "liq")""", new RecordingContext()), "liq")));
    }

    [Theory]
    [InlineData(SizeMode.FixedQuantity, 3, FillRules.Terminal, 3)]
    [InlineData(SizeMode.FixedCash, 1004, FillRules.Terminal, 10)]
    [InlineData(SizeMode.PercentOfEquity, 10, FillRules.Terminal, 1000 / 100.4)]
    [InlineData(SizeMode.PercentOfEquity, 10, FillRules.TradingView, 10)]
    public void Default_entry_qty_sizes_as_the_strategy_would(SizeMode mode, double value, FillRules rules, double expected)
    {
        // Price 100.4. Under TradingView's rules a percent size is worked out at the price on the tick (100).
        var ctx = new RecordingContext
        {
            Equity = 10000,
            Properties = new StrategyProperties(Capital: 10000, SizeMode: mode, SizeValue: value, FillRules: rules) { Mintick = 1 },
        };
        var runner = Run("""plot(strategy.default_entry_qty(100.4), "q")""", ctx, mintick: 1);
        Assert.Equal(expected, Last(runner, "q"), 6);
    }

    [Fact]
    public void Default_entry_qty_is_na_for_a_risk_size_or_a_bad_price()
    {
        var ctx = new RecordingContext { Properties = new StrategyProperties(Capital: 10000, SizeMode: SizeMode.RiskToStop) };
        Assert.True(double.IsNaN(Last(Run("""plot(strategy.default_entry_qty(close), "q")""", ctx), "q")));
        var fixedSize = new RecordingContext { Properties = new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity) };
        Assert.True(double.IsNaN(Last(Run("""plot(strategy.default_entry_qty(0), "q")""", fixedSize), "q")));
    }

    [Fact]
    public void Account_currency_is_the_symbol_currency()
    {
        var runner = Run("""plot(strategy.account_currency == "USD" ? 1 : 0, "usd")""", new RecordingContext(),
            symbol: new PineSymbolInfo { Currency = "USD" });
        Assert.Equal(1, Last(runner, "usd"));
    }
}
