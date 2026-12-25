using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// TradingView sizes a percent-of-equity order from the bar it was given on, rounds the quantity
    /// down to six decimals, skips an entry it cannot pay for, and lets market orders of one cancel
    /// group all fill on the same bar. Numbers are worked by hand beside each test; flat bars are
    /// 100 / 101 / 99 / 100 and every order here is given on bar 2 (and bar 3), filling at the next open.
    /// </summary>
    public class StrategyTradingViewSizingTests
    {
        private static StrategyProperties Pct(FillRules rules, double percent, int pyramiding = 1,
            double commission = 0, CommissionKind kind = CommissionKind.PerOrder, double capital = 10000) =>
            Props(pyramiding: pyramiding, mode: SizeMode.PercentOfEquity, size: percent, rules: rules,
                commission: commission, capital: capital) with { CommissionKind = kind };

        private static EntryOrder Auto(string id, OrderSide side = OrderSide.Buy, string? group = null) =>
            new(id, side, null, null, null, group, null, OcaType.Cancel);

        // Signal bar 2 closes 103; bar 3 opens 100 (the fill). TradingView: 20 percent of 10000 = 2000,
        // divided by the SIGNAL close 103 = 19.4174757..., rounded down to 19.417475. The Terminal rules
        // divide by the fill price: 2000 / 100 = 20.
        [Fact]
        public void Percent_of_equity_divides_by_the_signal_bar_close_and_floors_at_six_decimals()
        {
            var bars = Flat(10);
            Set(bars, 2, 100, 104, 99, 103);
            Set(bars, 3, 100, 101, 99, 100);
            Action<int, IStrategyContext> s = (i, c) => { if (i == 2) c.Entry(Auto("A")); };

            Assert.Equal(19.417475, Go(Pct(FillRules.TradingView, 20), bars, s).Entries.Single().Quantity, 9);
            Assert.Equal(20.0, Go(Pct(FillRules.Terminal, 20), bars, s).Entries.Single().Quantity, 9);
        }

        // Pyramiding 3, 1 cash per order, 20 percent. A (bar 2, close 100): (2000 - 1) / 100 = 19.99,
        // filled at bar 3's open 100, the entry commission 1 leaves equity 9999. B is given on bar 3
        // (close 110): equity there = 9999 + (110 - 100) * 19.99 = 10198.9, 20 percent = 2039.78, less 1
        // = 2038.78, / 110 = 18.5343636, floored 18.534363.
        [Fact]
        public void Equity_includes_the_open_profit_and_the_cash_commission_comes_off_the_order()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 111, 99, 110);
            Set(bars, 4, 110, 111, 99, 110);
            var o = Go(Pct(FillRules.TradingView, 20, pyramiding: 3, commission: 1), bars, (i, c) =>
            {
                if (i == 2) c.Entry(Auto("A"));
                if (i == 3) c.Entry(Auto("B"));
            });

            var q = o.Entries.Select(f => f.Quantity).ToArray();
            Assert.Equal(19.99, q[0], 9);
            Assert.Equal(18.534363, q[1], 9);
        }

        // 100 percent of 10000 at the signal close 100 = 100 units. Bar 3 opens at 101: 100 * 101 = 10100
        // is more than the 10000 there is, so the entry is not filled. Bar 3 opening at 99.5 costs 9950: it
        // fills. The Terminal rules size at the fill and always fill.
        [Fact]
        public void An_entry_that_costs_more_than_the_equity_is_not_filled()
        {
            Action<int, IStrategyContext> s = (i, c) => { if (i == 2) c.Entry(Auto("A")); };
            var dear = Flat(10); Set(dear, 3, 101, 102, 100, 101);
            var cheap = Flat(10); Set(cheap, 3, 99.5, 101, 99, 100);

            Assert.Empty(Go(Pct(FillRules.TradingView, 100), dear, s).Entries);
            Assert.Equal(100.0, Go(Pct(FillRules.TradingView, 100), cheap, s).Entries.Single().Quantity, 9);
            Assert.Single(Go(Pct(FillRules.Terminal, 100), dear, s).Entries);
        }

        // Up (buy) and Dn (sell) are market orders of one cancel group given on bar 2. TradingView fills
        // both at bar 3's open 100: Up opens, Dn closes it at 100 (profit 0) and opens the short.
        // The Terminal rules cancel Dn when Up fills.
        [Fact]
        public void Market_orders_of_one_cancel_group_both_fill_on_the_same_bar()
        {
            Action<int, IStrategyContext> s = (i, c) =>
            {
                if (i != 2) return;
                c.Entry(new EntryOrder("Up", OrderSide.Buy, 1, null, null, "box", null, OcaType.Cancel));
                c.Entry(new EntryOrder("Dn", OrderSide.Sell, 1, null, null, "box", null, OcaType.Cancel));
            };
            var tv = Go(Props(rules: FillRules.TradingView), Flat(10), s);
            var terminal = Go(Props(), Flat(10), s);

            Assert.Equal(new[] { "Up", "Dn" }, tv.Entries.Select(f => f.EntryId).ToArray());
            Assert.Equal(0.0, tv.Trades.First(t => t.EntryId == "Up").Pnl, 9);
            Assert.Equal(new[] { "Up" }, terminal.Entries.Select(f => f.EntryId).ToArray());
        }

        // Same bars as the unaffordable-entry test (100 units at 101 = 10100 against 10000): with the
        // margin at 0 (a v5 script's default) the entry is taken; at 100 (v6's default) it is not.
        [Fact]
        public void Margin_zero_never_skips_an_entry_and_margin_100_does()
        {
            Action<int, IStrategyContext> s = (i, c) => { if (i == 2) c.Entry(Auto("A")); };
            var dear = Flat(10); Set(dear, 3, 101, 102, 100, 101);

            var none = Pct(FillRules.TradingView, 100) with { MarginLong = 0, MarginShort = 0 };
            var full = Pct(FillRules.TradingView, 100) with { MarginLong = 100, MarginShort = 100 };

            Assert.Equal(100.0, Go(none, dear, s).Entries.Single().Quantity, 9);
            Assert.Empty(Go(full, dear, s).Entries);
            // Only the side's own margin counts: a long entry with margin_short 0 is still checked.
            Assert.Empty(Go(full with { MarginShort = 0 }, dear, s).Entries);
        }

        // v5 and older: no margin arguments means 0; v6 means 100; an explicit 100 on v5 is 100.
        [Theory]
        [InlineData("//@version=5\nstrategy(\"T\")\nplot(close)\n", 0, 0)]
        [InlineData("//@version=6\nstrategy(\"T\")\nplot(close)\n", 100, 100)]
        [InlineData("//@version=5\nstrategy(\"T\", margin_long=100, margin_short=100)\nplot(close)\n", 100, 100)]
        [InlineData("//@version=6\nstrategy(\"T\", margin_long=0, margin_short=0)\nplot(close)\n", 0, 0)]
        public void Pine_margin_defaults_follow_the_version(string source, double lng, double shrt)
        {
            var r = AccessibleTrader.Core.PineScript.Host.PineStrategyDeclaration.Read(source, 1.0, FillRules.TradingView);
            Assert.Equal((lng, shrt), (r.Properties.MarginLong, r.Properties.MarginShort));
        }
    }
}
