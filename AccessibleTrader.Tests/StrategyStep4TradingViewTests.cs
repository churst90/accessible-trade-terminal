using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Step 4b: the TradingView fill model (design section 7.2). The bar is the path open, the
    /// extreme nearer the open, the other extreme, the close; resting orders fill in path order;
    /// slippage is in price units; no spread and no carry. Expected fills are worked out by hand
    /// beside each test, flat bars are 100 / 101 / 99 / 100.
    /// </summary>
    public class StrategyStep4TradingViewTests
    {
        private static StrategyProperties Tv(double slippage = 0, double spread = 0,
            SlippageUnit unit = SlippageUnit.PriceUnits, int pyramiding = 1) =>
            Props(pyramiding: pyramiding, rules: FillRules.TradingView, slippage: slippage, spread: spread, unit: unit);

        private static EntryOrder Buy(string id, double qty = 1, double? limit = null, double? stop = null) =>
            new(id, OrderSide.Buy, qty, limit, stop);

        private static Action<int, IStrategyContext> Bracket(double? tp, double? sl) => (i, c) =>
        {
            if (i != 2) return;
            c.Entry(Buy("A", 1));
            c.Exit(new ExitOrder("br", "A", tp, sl, null));
        };

        // Long at 100 (bar 3 open). Bar 5 is 100/103.5/96/100: the high is 3.5 from the open and the low
        // is 4, so the path goes up first and the target 103 is met before the stop 98. TradingView exits
        // at 103; the Terminal rules take the stop (98) on the same bar.
        [Fact]
        public void The_target_fills_first_when_the_high_is_nearer_the_open()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 96, 100);
            var tv = Go(Tv(), bars, Bracket(103, 98));
            var terminal = Go(Props(), bars, Bracket(103, 98));

            Assert.Equal(103.0, Assert.Single(tv.Trades).ExitPrice, 9);
            Assert.Equal(98.0, Assert.Single(terminal.Trades).ExitPrice, 9);
        }

        // Bar 5 is 100/102/98/100: the high and the low are both 2 from the open, a tie. The tie goes to
        // the low first, so the stop at 98.5 is met before the target at 101.5.
        [Fact]
        public void A_tie_between_the_extremes_goes_to_the_low_first()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 102, 98, 100);
            var o = Go(Tv(), bars, Bracket(101.5, 98.5));

            Assert.Equal(98.5, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // Bar 5 is 100/101/97/99: the high is nearer, so the path is 100, 101, 97, 99. Nothing at the
        // high (target 103 unreached); the stop 98 fills on the way down. Slippage is half a point in
        // price units: the market entry fills at 100 + 0.5, the stop exit at 98 - 0.5.
        [Fact]
        public void Slippage_is_in_price_units_on_market_orders_and_stops()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 101, 97, 99);
            var o = Go(Tv(slippage: 0.5), bars, Bracket(103, 98));

            Assert.Equal(100.5, o.Entries.Single().Price, 9);
            Assert.Equal(97.5, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // A resting limit fills on touch with no slippage even when slippage is set: the target 103.
        [Fact]
        public void A_limit_fills_with_no_slippage()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99.5, 100);
            var o = Go(Tv(slippage: 0.5), bars, Bracket(103, 98));

            Assert.Equal(103.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // A spread of 1 percent is ignored: the market entry fills at the open, 100.
        [Fact]
        public void There_is_no_spread()
        {
            var o = Go(Tv(spread: 0.01), Flat(8), (i, c) => { if (i == 2) c.Entry(Buy("A")); });
            Assert.Equal(100.0, o.Entries.Single().Price, 9);
        }

        // Carry: 1 percent funding every hour on a long of 1 at 100 held from bar 3 to the end, flat
        // price. The Terminal rules charge it, TradingView does not: its profit is exactly zero.
        [Fact]
        public void There_is_no_carry()
        {
            var carry = new CarryTerms(0.01, 1.0, 0.0);
            Action<int, IStrategyContext> act = (i, c) => { if (i == 2) c.Entry(Buy("A")); };
            var tv = Go(Tv(), Flat(12), act, carry);
            var terminal = Go(Props(), Flat(12), act, carry);

            Assert.Equal(0.0, Assert.Single(tv.Trades).Pnl, 9);
            Assert.True(Assert.Single(terminal.Trades).Pnl < 0);
        }

        // A stop that the bar opens beyond fills at the open: long at 100, stop 98, bar 5 opens at 96.
        [Fact]
        public void A_gap_through_a_stop_fills_at_the_open()
        {
            var bars = Flat(12);
            Set(bars, 5, 96, 97, 95, 96);
            var o = Go(Tv(), bars, Bracket(null, 98));

            Assert.Equal(96.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // Buy limit 99 given on bar 2 with a stop at 98. Bar 3 is 100/101/97/98: the high is nearer so
        // the path is 100, 101, 97, 98. Going down it meets 99 (the entry fills at 99) and then 98 (the
        // stop fills at 98), both on bar 3. The Terminal rules never stop an entry on its fill bar.
        [Fact]
        public void An_entry_that_fills_along_the_path_can_be_stopped_later_on_the_same_bar()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 101, 97, 98);
            Action<int, IStrategyContext> act = (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1, limit: 99));
                c.Exit(new ExitOrder("s", "A", null, 98, null));
            };
            var tv = Go(Tv(), bars, act);
            var terminal = Go(Props(), bars, act);

            var t = Assert.Single(tv.Trades);
            Assert.Equal((99.0, 98.0, bars[3].Date), (t.EntryPrice, t.ExitPrice, t.ExitTime));
            Assert.NotEqual(bars[3].Date, Assert.Single(terminal.Trades).ExitTime);
        }

        // A stop entry above the open: buy stop 102 on bar 3 (100/103/99/101). The high is 3 from the
        // open and the low 1, so the path is 100, 99, 103, 101: the stop is met going up at 102 and fills
        // there plus half a point of slippage.
        [Fact]
        public void A_stop_entry_fills_where_the_path_meets_it_with_slippage()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 103, 99, 101);
            var o = Go(Tv(slippage: 0.5), bars, (i, c) => { if (i == 2) c.Entry(Buy("A", 1, stop: 102)); });

            Assert.Equal(102.5, o.Entries.Single().Price, 9);
        }

        // Stop-limit buy, stop 102, limit 101.5. Bar 3 (100/103/100/102): path 100, 100, 103, 102. The
        // stop fires at 102 on the way up, the limit of 101.5 is below it and the path never comes back
        // to 101.5 (it ends at 102), so it rests. Bar 4 (102/102/101/101.5) touches 101.5 and fills there.
        [Fact]
        public void A_stop_limit_entry_fires_on_one_bar_and_fills_at_its_limit_on_a_later_one()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 103, 100, 102);
            Set(bars, 4, 102, 102, 101, 101.5);
            var o = Go(Tv(), bars, (i, c) => { if (i == 2) c.Entry(Buy("A", 1, limit: 101.5, stop: 102)); });

            var e = o.Entries.Single();
            Assert.Equal((101.5, bars[4].Date), (e.Price, e.Time));
        }

        // The rules used are reported: TradingView when the properties ask, Terminal by default.
        [Fact]
        public void The_result_reports_the_rules_actually_used()
        {
            Action<int, IStrategyContext> none = (_, _) => { };
            Assert.Equal(FillRules.TradingView, Go(Tv(), Flat(6), none).Result.RulesUsed);
            Assert.Equal(FillRules.Terminal, Go(Props(), Flat(6), none).Result.RulesUsed);
            Assert.Equal(FillRules.Terminal, new StrategyProperties().FillRules);
        }

        // The last bar only fills: an exit that the last bar reaches does not fire, the end of data closes
        // at the close with its own reason.
        [Fact]
        public void The_last_bar_does_not_fire_exits_and_the_end_of_data_closes_at_the_close()
        {
            var bars = Flat(8);
            Set(bars, 7, 100, 104, 96, 100.5);
            var o = Go(Tv(), bars, Bracket(103, 98));

            var t = Assert.Single(o.Trades);
            Assert.Equal(("End of data", 100.5), (t.ExitReason, t.ExitPrice));
        }

        // Review item 1. Buy limit 99.5 with 0.5 price units of slippage. Bar 3 is 100/101/99/100: the
        // high and the low are both 1 from the open, a tie goes to the low, so the path is 100, 99, 101,
        // 100 and the limit is met going down at 99.5. A limit entry pays no slippage: 99.5, not 100.
        [Fact]
        public void A_limit_entry_pays_no_slippage()
        {
            var o = Go(Tv(slippage: 0.5), Flat(8), (i, c) => { if (i == 2) c.Entry(Buy("A", 1, limit: 99.5)); });

            Assert.Equal(99.5, Assert.Single(o.Entries).Price, 9);
        }

        // Review item 2. Long fills at 100 on bar 3 (100/100.5/99.8/100: the low 99.8 is nearer, no
        // trigger of the initial stop at 99). Trail with no activation, offset 1: stop 99 at the fill,
        // 99.5 after bar 3. Bar 4 is 103/104/100/101: path 103, 104, 100, 101. At the open best is 103
        // (stop 102); at the high best is 104 (stop 103); going down to 100 the stop at 103 fills at 103.
        // Without the update at the high the stop would still be 102 and fill there.
        [Fact]
        public void A_price_trail_follows_each_vertex_of_the_path_within_the_bar()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 100.5, 99.8, 100);
            Set(bars, 4, 103, 104, 100, 101);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("trail", "A", null, null, new TrailSpec(null, 1, null)));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((103.0, "Trailing stop hit", bars[4].Date), (t.ExitPrice, t.ExitReason, t.ExitTime));
        }
    }
}
