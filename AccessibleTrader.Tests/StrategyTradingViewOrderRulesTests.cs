using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// TradingView rules found with probes p6 and p7 (2026-12-26): an entry's reversal is sized when it
    /// is given, a whole-entry exit under first in, first out keeps working after other exits closed its
    /// trade, and the account is marked as the price reaches each point of the bar's path. Flat bars are
    /// 100 / 101 / 99 / 100.
    /// </summary>
    public class StrategyTradingViewOrderRulesTests
    {
        private static StrategyProperties Tv(int pyramiding = 1, bool fifo = false, bool onClose = false,
            double commission = 0) =>
            new(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1, CommissionRate: commission,
                PyramidingLimit: pyramiding, FillRules: FillRules.TradingView, FillOnBarClose: onClose)
            { Mintick = 1, CloseOldestFirst = fifo };

        // A buy limit "L2" for 0.5 at 97 is given on bar 2 while flat; a market short "S" for 1 is given
        // on bar 3 and opens at bar 4's open. Bar 5 dips to 96 and fills the limit. Given while flat, it
        // was given no reversal: it is a plain buy of 0.5 that takes half the short off, and the other
        // half stays open to the end. Under the Terminal rules it would have reversed the short.
        [Fact]
        public void A_limit_given_while_flat_only_reduces_a_short_opened_later()
        {
            var bars = Flat(10);
            Set(bars, 5, 100, 101, 96, 100);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("L2", OrderSide.Buy, 0.5, 97, null));
                if (i == 3) c.Entry(new EntryOrder("S", OrderSide.Sell, 1, null, null));
            });

            Assert.All(o.Trades, t => Assert.Equal("S", t.EntryId));
            var byL2 = Assert.Single(o.Trades, t => t.ExitId == "L2");
            Assert.Equal(0.5, byL2.Quantity, 9);
            Assert.Equal(97.0, byL2.ExitPrice, 9);
            Assert.Equal(0.5, o.Trades.Where(t => t.ExitId != "L2").Sum(t => t.Quantity), 9);
        }

        // The same limit given while the short is open reverses it: the short closes and 0.5 opens long.
        [Fact]
        public void A_limit_given_against_an_open_short_reverses_it()
        {
            var bars = Flat(10);
            Set(bars, 5, 100, 101, 96, 100);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("S", OrderSide.Sell, 1, null, null));
                if (i == 3) c.Entry(new EntryOrder("L2", OrderSide.Buy, 0.5, 97, null));
            });

            var shortTrade = Assert.Single(o.Trades, t => t.EntryId == "S");
            Assert.Equal("L2", shortTrade.ExitId);
            Assert.Equal(1.0, shortTrade.Quantity, 9);
            Assert.Equal(0.5, Assert.Single(o.Trades, t => t.EntryId == "L2").Quantity, 9);
        }

        // Pyramiding 2, first in, first out. "A" buys 0.5 at bar 3's open, "B" 1 at bar 4's. Each has an
        // exit for the whole entry: XB a stop at 95, XA a stop at 94. Bar 6 falls to 93: XB takes 1, the
        // oldest first, so all of A and half of B, which closes A's trade. XA still has A's 0.5 of its own
        // to fill, so at 94 it closes the rest of B, and nothing is left at the end (probe p7 trade 346).
        [Fact]
        public void A_whole_exit_keeps_working_after_first_in_first_out_closed_its_trade()
        {
            var bars = Flat(12);
            Set(bars, 6, 100, 100.5, 93, 94);
            var o = Go(Tv(pyramiding: 2, fifo: true), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, 0.5, null, null));
                if (i == 3) c.Entry(new EntryOrder("B", OrderSide.Buy, 1, null, null));
                if (i >= 3) c.Exit(new ExitOrder("XA", "A", null, 94, null));
                if (i >= 3) c.Exit(new ExitOrder("XB", "B", null, 95, null));
            });

            Assert.Collection(o.Trades,
                t => { Assert.Equal(("A", "XB", 95.0), (t.EntryId, t.ExitId, t.ExitPrice)); Assert.Equal(0.5, t.Quantity, 9); },
                t => { Assert.Equal(("B", "XB", 95.0), (t.EntryId, t.ExitId, t.ExitPrice)); Assert.Equal(0.5, t.Quantity, 9); },
                t => { Assert.Equal(("B", "XA", 94.0), (t.EntryId, t.ExitId, t.ExitPrice)); Assert.Equal(0.5, t.Quantity, 9); });
        }

        // A short of 1 opens at 100 on bar 3. A buy limit for 2 at 96, given against it, reverses it on
        // bar 5 (100/104/95/96), whose path goes up first. At the high the short is still open, 4 down:
        // the account's drawdown is 4, though the short is gone by the end of the bar (probe p7).
        [Fact]
        public void A_short_closed_inside_the_bar_is_marked_at_the_high_it_passed_first()
        {
            var bars = Flat(10);
            Set(bars, 5, 100, 104, 95, 96);
            var o = Go(Tv(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("S", OrderSide.Sell, 1, null, null));
                if (i == 3) c.Entry(new EntryOrder("L", OrderSide.Buy, 2, 96, null));
            });

            Assert.Equal(96.0, Assert.Single(o.Trades, t => t.EntryId == "S").ExitPrice, 9);
            Assert.Equal(4.0, o.Broker.Statistics.MaxDrawdown, 9);
        }

        // As above, but XA's stop is at 90 and bar 6 stops at 94.5, so XB alone fills, taking all of A
        // and half of B. B's other half is left with XB's own quantity spent: XB, given again every bar,
        // is not armed again, so when bar 9 falls to 89 that half goes to XA at 90, not to XB at 95.
        [Fact]
        public void A_whole_exit_whose_own_quantity_is_spent_is_not_armed_again()
        {
            var bars = Flat(12);
            Set(bars, 6, 100, 100.5, 94.5, 96);
            Set(bars, 9, 100, 100.5, 89, 90);
            var o = Go(Tv(pyramiding: 2, fifo: true), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, 0.5, null, null));
                if (i == 3) c.Entry(new EntryOrder("B", OrderSide.Buy, 1, null, null));
                if (i >= 3) c.Exit(new ExitOrder("XA", "A", null, 90, null));
                if (i >= 3) c.Exit(new ExitOrder("XB", "B", null, 95, null));
            });

            Assert.Equal(("B", "XA", 90.0), (o.Trades[^1].EntryId, o.Trades[^1].ExitId, o.Trades[^1].ExitPrice));
            Assert.Equal(3, o.Trades.Count);
            Assert.DoesNotContain(o.Fills, f => f.Quantity <= 0);
            Assert.Equal(1.5, o.Trades.Sum(t => t.Quantity), 9);
        }

        // Orders processed on the close, commission 0.1%: a buy given on bar 2 fills at its close, 100.
        // Every later point is above 100, yet the trade's drawdown is its entry commission, 0.1, not less:
        // the fill price is the trade's first point (probe p7, 43 trades).
        [Fact]
        public void A_fill_at_the_close_is_the_trades_first_point()
        {
            var bars = Flat(10);
            for (int k = 3; k < 10; k++) Set(bars, k, 102, 106, 101, 104);
            List<TradeInfo> closed = new();
            Go(Tv(onClose: true, commission: 0.001), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("L", OrderSide.Buy, 1, null, null));
                if (i == 4) c.Close(new CloseOrder("C", FromEntry: "L"));
                if (i == 6) closed = c.ClosedTrades.ToList();
            });

            var t = Assert.Single(closed);
            Assert.Equal(100.0, t.EntryPrice, 9);
            Assert.Equal(0.1, t.MaxDrawdown, 9);
        }
    }
}
