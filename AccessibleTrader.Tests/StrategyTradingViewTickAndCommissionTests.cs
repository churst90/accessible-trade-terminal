using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// TradingView rules only: fill prices rounded to the tick, the trade record carrying entry
    /// AND exit commission, a per-order commission split across the entries one close ends, and the
    /// exit label. Flat bars are 100 / 101 / 99 / 100; a position opens at bar 3's open.
    /// </summary>
    public class StrategyTradingViewTickAndCommissionTests
    {
        private static StrategyProperties Tv(double mintick = 1, CommissionKind kind = CommissionKind.Percent,
            double commission = 0, int pyramiding = 1) =>
            new(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1, CommissionRate: commission,
                PyramidingLimit: pyramiding, FillRules: FillRules.TradingView, CommissionKind: kind,
                SlippageUnit: SlippageUnit.PriceUnits)
            { Mintick = mintick };

        private static EntryOrder Buy(string id, double qty = 1) => new(id, OrderSide.Buy, qty, null, null);

        // Bar 3 opens at 100.5 and 100.49: a market entry is rounded to the nearest tick, a half up.
        // 100.5 -> 101; 100.49 -> 100. A tick of 0 (not set) leaves the price alone.
        [Theory]
        [InlineData(100.5, 1.0, 101.0)]
        [InlineData(100.49, 1.0, 100.0)]
        [InlineData(100.49, 0.0, 100.49)]
        public void A_market_entry_fills_at_the_open_rounded_to_the_tick(double open, double tick, double expected)
        {
            var bars = Flat(8);
            Set(bars, 3, open, 101, 99, 100);
            var o = Go(Tv(tick), bars, (i, c) => { if (i == 2) c.Entry(Buy("A")); });
            Assert.Equal(expected, o.Entries.Single().Price, 9);
        }

        // Bar 5 is 100/100.5/97/99: the path goes up first, then down through the stop 98.4, which
        // is rounded to the nearest tick: 98 (98.4 -> 98). A target of 102.5 would be 103, a half up.
        [Fact]
        public void A_stop_level_fills_at_the_nearest_tick()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 100.5, 97, 99);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", null, 98.4, null));
            });
            Assert.Equal(98.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // A resting limit buy at 99.6 rests on the tick at its price or better: 99 (probe p7, buy
        // limits at cent levels, 27 trades). Bar 3 (100/101/99/100) reaches 99 at its low and fills
        // there; to the nearest tick it would have been 100.
        [Fact]
        public void A_limit_buy_rests_on_the_tick_below()
        {
            var o = Go(Tv(), Flat(8), (i, c) => { if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, 1, 99.6, null)); });
            Assert.Equal(99.0, o.Entries.Single().Price, 9);
        }

        [Fact]
        public void A_target_level_fills_at_the_nearest_tick()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 104, 99.5, 100);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", 102.5, null, null));
            });
            Assert.Equal(103.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // As the existing trail test: long at 100, trail offset 1 from the fill. Bar 4 is
        // 103/104.6/100/101: the high 104.6 is nearer the open than the low 100 is, so the path goes
        // up first; best 104.6, stop 103.6. A trailing stop rounds against the trader: 103.6 -> 103
        // (nearest would be 104).
        [Fact]
        public void A_trailing_stop_rounds_down_for_a_long()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 100.5, 99.8, 100);
            Set(bars, 4, 103, 104.6, 100, 101);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("trail", "A", null, null, new TrailSpec(null, 1, null)));
            });
            Assert.Equal(103.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // Quantity 1, 2 per unit. Long at 100, target 103: gross 3. Entry commission 2 and exit 2.
        // TradingView's trade: commission 4, profit 3 - 4 = -1. Terminal rules keep the exit row's
        // own figures: commission 2, profit 3 - 2 = 1. Equity is the same under both: 10000 - 1.
        [Fact]
        public void The_trade_carries_entry_and_exit_commission_under_TradingView_rules_only()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99.5, 100);
            Action<int, IStrategyContext> script = (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", 103, null, null));
            };
            var tv = Go(Tv(commission: 2, kind: CommissionKind.PerUnit), bars, script);
            var terminal = Go(new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1,
                CommissionRate: 2, CommissionKind: CommissionKind.PerUnit), bars, script);

            var t = Assert.Single(tv.Trades);
            Assert.Equal((4.0, -1.0), (t.Commission, t.Pnl));
            var u = Assert.Single(terminal.Trades);
            Assert.Equal((2.0, 1.0), (u.Commission, u.Pnl));
            Assert.Equal(9999.0, tv.Result.Equity[^1].Equity, 9);
            Assert.Equal(9999.0, terminal.Result.Equity[^1].Equity, 9);
        }

        // Per order, 1 each. A (qty 1) opens on bar 3 and B (qty 3) on bar 4; one close ends both on
        // bar 7. Entries pay 1 each. The one exit order pays 1, split by quantity: A 1/4, B 3/4.
        // A's trade: 1 + 0.25 = 1.25; B's: 1 + 0.75 = 1.75. The exit row is named by the comment.
        [Fact]
        public void One_close_order_pays_its_commission_once_split_by_quantity()
        {
            var bars = Flat(12);
            var o = Go(Tv(commission: 1, kind: CommissionKind.PerOrder, pyramiding: 3), bars, (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 3));
                if (i == 6) c.Close(new CloseOrder("close", 1.0, "Close entry(s) order", FromEntry: null));
            });
            Assert.Equal(2, o.Trades.Count);
            Assert.Equal(1.25, o.Trades[0].Commission, 9);
            Assert.Equal(1.75, o.Trades[1].Commission, 9);
            Assert.All(o.Trades, t => Assert.Equal("Close entry(s) order", t.ExitId));
            // Equity pays 1 + 1 + 1 = 3 in all, not 4: 10000 - 3 (flat bars, no price change).
            Assert.Equal(9997.0, o.Result.Equity[^1].Equity, 9);
        }
    }
}
