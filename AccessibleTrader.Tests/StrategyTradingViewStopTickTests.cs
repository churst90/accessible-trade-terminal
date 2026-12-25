using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// TradingView rules: a resting stop sits on the symbol's tick, rounded AGAINST the trader (a buy
    /// stop up, a sell stop down), and the rounding also decides whether a bar reached it. A bar that
    /// opens through a stop fills at the open on the NEAREST tick. Plus the percent-of-equity size
    /// from the tick-rounded signal close, and the exit row's label. Tick 1 throughout. Flat bars are
    /// 100 / 101 / 99 / 100 (the path goes open, low, high, close on a tie); entries are given on
    /// bar 2 and a market order fills at bar 3's open 100.
    /// </summary>
    public class StrategyTradingViewStopTickTests
    {
        private static StrategyProperties Tv(double commission = 0, CommissionKind kind = CommissionKind.PerOrder,
            int pyramiding = 1) =>
            new(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1, CommissionRate: commission,
                PyramidingLimit: pyramiding, FillRules: FillRules.TradingView, CommissionKind: kind,
                SlippageUnit: SlippageUnit.PriceUnits)
            { Mintick = 1 };

        private static StrategyProperties Terminal() => new(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1);

        private static EntryOrder Buy(string id, double qty = 1, double? stop = null) =>
            new(id, OrderSide.Buy, qty, null, stop);

        private static EntryOrder Sell(string id, double qty = 1, double? stop = null) =>
            new(id, OrderSide.Sell, qty, null, stop);

        /// <summary>Every bar from 3 on is the same shape, so a resting order has several chances.</summary>
        private static List<Ohlcv> Bars(int n, double open, double high, double low, double close)
        {
            var bars = Flat(n);
            for (int i = 3; i < n; i++) Set(bars, i, open, high, low, close);
            return bars;
        }

        // Buy stop entry 100.3 rests at 101 (ceil), not 100 (nearest or floor). Bar 3 is 100/101/99/100:
        // low first, then up through 101, which fills there (no slippage). The same order is not
        // reached by a bar with high 100.8: 100.8 < 101, though it is above 100.3 (and above the
        // nearest tick, 100).
        [Fact]
        public void A_buy_stop_entry_rests_one_tick_up_and_fills_there()
        {
            Action<int, IStrategyContext> s = (i, c) => { if (i == 2) c.Entry(Buy("A", stop: 100.3)); };

            Assert.Equal(101.0, Go(Tv(), Flat(8), s).Entries.Single().Price, 9);
        }

        [Fact]
        public void The_rounded_buy_stop_decides_that_a_lower_high_does_not_reach_it()
        {
            Assert.Empty(Go(Tv(), Bars(8, 100, 100.8, 99, 100),
                (i, c) => { if (i == 2) c.Entry(Buy("A", stop: 100.3)); }).Entries);
        }

        // Sell stop entry 99.7 rests at 99 (floor), not 100 (nearest). Bar 3 low 99 reaches it:
        // open 100, down to 99 fills there. A bar with low 99.2 does not (99.2 > 99), though it is
        // below 99.7.
        [Fact]
        public void A_sell_stop_entry_rests_one_tick_down_and_fills_there()
        {
            Action<int, IStrategyContext> s = (i, c) => { if (i == 2) c.Entry(Sell("A", stop: 99.7)); };

            Assert.Equal(99.0, Go(Tv(), Flat(8), s).Entries.Single().Price, 9);
        }

        [Fact]
        public void The_rounded_sell_stop_decides_that_a_higher_low_does_not_reach_it()
        {
            Assert.Empty(Go(Tv(), Bars(8, 100, 101, 99.2, 100),
                (i, c) => { if (i == 2) c.Entry(Sell("A", stop: 99.7)); }).Entries);
        }

        // A long's stop-loss is a sell stop: 98.6 rests at 98 (floor; nearest would be 99). Bar 5 is
        // 100/100.5/97/99: high first, then down through 98, fills at 98. Bar 5 with low 98.2 stays
        // above 98 and does not stop the trade out (it is under 98.6, so unrounded it would).
        [Fact]
        public void A_longs_stop_loss_rests_one_tick_down()
        {
            Action<int, IStrategyContext> s = (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", null, 98.6, null));
            };
            var hit = Flat(12); Set(hit, 5, 100, 100.5, 97, 99);
            Assert.Equal(98.0, Assert.Single(Go(Tv(), hit, s).Trades).ExitPrice, 9);
        }

        [Fact]
        public void The_rounded_stop_loss_decides_that_a_higher_low_does_not_stop_a_long_out()
        {
            var close_call = Flat(12); Set(close_call, 5, 100, 100.5, 98.2, 99);
            var o = Go(Tv(), close_call, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", null, 98.6, null));
            });
            Assert.DoesNotContain(o.Trades, t => t.ExitReason.Contains("Stop"));
        }

        // A short's stop-loss is a buy stop: 101.4 rests at 102 (ceil; nearest and floor give 101,
        // which the flat bars' high of 101 would touch). Bar 5 is 100/103/99.5/100: the low is nearer
        // the open, so low first, then up through 102, filling there. With bar 5 high 101.6, the
        // stop at 102 is not reached (101.6 is over the unrounded 101.4).
        [Fact]
        public void A_shorts_stop_loss_rests_one_tick_up()
        {
            Action<int, IStrategyContext> s = (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Sell("A"));
                c.Exit(new ExitOrder("x", "A", null, 101.4, null));
            };
            var hit = Flat(12); Set(hit, 5, 100, 103, 99.5, 100);
            Assert.Equal(102.0, Assert.Single(Go(Tv(), hit, s).Trades).ExitPrice, 9);
        }

        [Fact]
        public void The_rounded_stop_loss_decides_that_a_lower_high_does_not_stop_a_short_out()
        {
            var close_call = Flat(12); Set(close_call, 5, 100, 101.6, 99.5, 100);
            var o = Go(Tv(), close_call, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Sell("A"));
                c.Exit(new ExitOrder("x", "A", null, 101.4, null));
            });
            Assert.DoesNotContain(o.Trades, t => t.ExitReason.Contains("Stop"));
        }

        // Terminal rules do not round a stop to a tick: the same short stop-loss 101.4 stays 101.4.
        // Bar 5 (100/103/99.5/100) reaches it and fills there.
        [Fact]
        public void Terminal_rules_leave_a_stop_level_alone()
        {
            var bars = Flat(12); Set(bars, 5, 100, 103, 99.5, 100);
            var o = Go(Terminal(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Sell("A"));
                c.Exit(new ExitOrder("x", "A", null, 101.4, null));
            });
            Assert.Equal(101.4, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // A bar that opens THROUGH the stop fills at the open, on the nearest tick (not the stop's
        // ceil/floor tick). Buy stop 100.3 (rests at 101), bar 3 opens 102.4 -> 102, 102.6 -> 103.
        // Sell stop 99.7 (rests at 99), bar 3 opens 96.4 -> 96, 96.6 -> 97.
        [Theory]
        [InlineData(true, 102.4, 102.0)]
        [InlineData(true, 102.6, 103.0)]
        [InlineData(false, 96.4, 96.0)]
        [InlineData(false, 96.6, 97.0)]
        public void A_bar_that_opens_through_a_stop_fills_at_the_open_on_the_nearest_tick(bool buy, double open, double expected)
        {
            var bars = Flat(8);
            Set(bars, 3, open, open + 0.2, open - 0.2, open);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(buy ? Buy("A", stop: 100.3) : Sell("A", stop: 99.7));
            });
            Assert.Equal(expected, o.Entries.Single().Price, 9);
        }

        // The same, for an exit: a long's sell stop 98.6 (rests at 98) and bar 5 opening at 97.4 -> 97,
        // 97.6 -> 98 (nearest; the stop's own floor would give 97 for both).
        [Theory]
        [InlineData(97.4, 97.0)]
        [InlineData(97.6, 98.0)]
        public void A_bar_that_opens_through_a_stop_loss_fills_at_the_open_on_the_nearest_tick(double open, double expected)
        {
            var bars = Flat(12);
            Set(bars, 5, open, open + 0.2, open - 0.2, open);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", null, 98.6, null));
            });
            Assert.Equal(expected, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // Short at 100, trail offset 1 from the fill. Bar 3 is 100/100.2/99.5/100: best 99.5, stop 100.5
        // (ceil 101, not reached). Bar 4 is 97/100/95.4/99: the high 100 is farther from the open than
        // the low 95.4 is... 3 against 1.6, so low first: best 95.4, stop 96.4. A short's trailing
        // stop is a buy stop and rounds UP: 96.4 -> 97 (nearest would be 96). The path then rises
        // from 95.4 to 100 and meets 97.
        [Fact]
        public void A_trailing_stop_rounds_up_for_a_short()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 100.2, 99.5, 100);
            Set(bars, 4, 97, 100, 95.4, 99);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Sell("A"));
                c.Exit(new ExitOrder("trail", "A", null, null, new TrailSpec(null, 1, null)));
            });
            Assert.Equal(97.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // Equity 100000, 100 percent, tick 1. The signal bar (2) closes 63558.21, which sizes as
        // 63558: 100000 / 63558 = 1.5733663..., floored at six decimals = 1.573366. Not the 1.57336 that
        // the raw close gives (100000 / 63558.21 = 1.5733611...). The fill at bar 3's open 63000 is
        // affordable (1.573366 * 63000 = 99121 < 100000). The Terminal rules divide by the fill:
        // 100000 / 63000 = 1.5873015873.
        [Fact]
        public void Percent_sizing_uses_the_signal_close_rounded_to_the_tick()
        {
            var bars = Flat(10);
            for (int i = 0; i < bars.Count; i++) Set(bars, i, 63000, 64000, 62000, 63000);
            Set(bars, 2, 63000, 64000, 62000, 63558.21);
            Action<int, IStrategyContext> s = (i, c) => { if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null)); };
            var tv = Tv() with { Capital = 100000, SizeMode = SizeMode.PercentOfEquity, SizeValue = 100 };
            var terminal = Terminal() with { Capital = 100000, SizeMode = SizeMode.PercentOfEquity, SizeValue = 100 };

            Assert.Equal(1.573366, Go(tv, bars, s).Entries.Single().Quantity, 9);
            Assert.Equal(100000.0 / 63000.0, Go(terminal, bars, s).Entries.Single().Quantity, 9);
        }

        // TradingView names the exit row by the exit's comment when it has one, else by its id.
        // Terminal rules keep the id either way. Long at 100, target 103 on bar 5 (100/104/99.5/100).
        [Theory]
        [InlineData("Take profit", "Take profit")]
        [InlineData(null, "x")]
        public void The_exit_row_is_named_by_the_comment_under_TradingView_rules_only(string? comment, string tvLabel)
        {
            var bars = Flat(12); Set(bars, 5, 100, 104, 99.5, 100);
            Action<int, IStrategyContext> s = (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A"));
                c.Exit(new ExitOrder("x", "A", 103, null, null, Comment: comment));
            };
            Assert.Equal(tvLabel, Assert.Single(Go(Tv(), bars, s).Trades).ExitId);
            Assert.Equal("x", Assert.Single(Go(Terminal(), bars, s).Trades).ExitId);
        }

        // Per order, 1 each; pyramiding 3. A (qty 1) opens on bar 3 and B (qty 3) on bar 4; entry R
        // (sell 2) is given on bar 6 and fills at bar 7's open: it reverses, closing A and B in ONE
        // order. ASSUMED, not from TradingView data (no trade list we hold covers a reversal): that one
        // closing order pays 1 once, split by quantity like a whole-position close: A 1/4 = 0.25,
        // B 3/4 = 0.75. Each trade carries its own entry's 1 as well: A 1.25, B 1.75. This pins OUR
        // choice. The Terminal rules charge the reversal's exit row 1 per lot: 1 each.
        [Fact]
        public void A_reversal_splits_one_closing_orders_commission_by_quantity()
        {
            Action<int, IStrategyContext> s = (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 3));
                if (i == 6) c.Entry(Sell("R", 2));
            };
            var tv = Go(Tv(commission: 1, pyramiding: 3), Flat(12), s);
            // (R's own short is closed at the end of the data, a third trade: not under test.)
            var rev = tv.Trades.Where(t => t.ExitId == "R").ToList();
            Assert.Equal(2, rev.Count);
            Assert.Equal(1.25, rev[0].Commission, 9);
            Assert.Equal(1.75, rev[1].Commission, 9);

            var terminal = Go(new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1,
                CommissionRate: 1, PyramidingLimit: 3, CommissionKind: CommissionKind.PerOrder), Flat(12), s);
            var terminalRev = terminal.Trades.Where(t => t.ExitId == "R").ToList();
            Assert.Equal(2, terminalRev.Count);
            Assert.All(terminalRev, t => Assert.Equal(1.0, t.Commission, 9));
        }
    }
}
