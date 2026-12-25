using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// An exit given again with the same id replaces the order (the contract), but what the order
    /// has already earned survives when it is the same order: a moved stop (break-even after the
    /// first target) and a running ATR trail keep their level, the way a fixed-distance trail does
    /// (SimulatedBroker.KeepRunningTrail). New levels (a different stop price) replace the lot, which
    /// is what a new signal from SignalStrategyAdapter means. Bars are flat 100/101/99/100 unless set;
    /// an order given on bar N fills at bar N+1's open.
    /// </summary>
    public class StrategyExitReissueTests
    {
        private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        private static EntryOrder Buy(string id, double qty) => new(id, OrderSide.Buy, qty, null, null, null, null, OcaType.Cancel);

        private static ExitOrder Tp1() => new("tp1", "A", 104, null, null, 0.5);

        // Long 2 at 100 (bar 3 open). Stop 95 with break-even after the first target, tp1 = half at 104.
        // Bar 4 is 100/105/100/104: tp1 fills at 104 and the stop moves to 100. The stop is given again
        // unchanged on every bar. Bar 5 is 103/103/99/100: its low of 99 is under the moved stop of 100,
        // so the rest leaves at 100 on bar 5. (If the stop had gone back to 95 nothing would fire.)
        [Fact]
        public void A_break_even_stop_given_again_unchanged_stays_at_break_even()
        {
            var bars = Flat(12);
            Set(bars, 4, 100, 105, 100, 104);
            Set(bars, 5, 103, 103, 99, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) { c.Entry(Buy("A", 2)); c.Exit(Tp1()); }
                if (i >= 2) c.Exit(new ExitOrder("stop", "A", null, 95, null, AfterFirstTarget: StopAdjustOnTp1.MoveToBreakeven));
            });

            Assert.Equal(2, o.Trades.Count);
            var last = o.Trades[^1];
            Assert.Equal((100.0, 5), (last.ExitPrice, (int)(last.ExitTime - T0).TotalHours));
        }

        // Same, but the stop is a different price after the move (a new signal's levels): it replaces
        // the break-even and is honoured. Stop 97 on bar 4: bar 5's low of 99 does not reach it, no
        // stop fires on bar 5; the trade stays open to the last bar (flat 100 close).
        [Fact]
        public void A_stop_with_new_levels_replaces_the_moved_stop()
        {
            var bars = Flat(12);
            Set(bars, 4, 100, 105, 100, 104);
            Set(bars, 5, 103, 103, 99, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) { c.Entry(Buy("A", 2)); c.Exit(Tp1()); }
                if (i >= 2) c.Exit(new ExitOrder("stop", "A", null, i >= 4 ? 97 : 95, null, AfterFirstTarget: StopAdjustOnTp1.MoveToBreakeven));
            });

            var last = o.Trades[^1];
            Assert.Equal(11, (int)(last.ExitTime - T0).TotalHours);
        }

        // ATR trail, period 1 (ATR = the bar's true range), multiple 0.5, no stop price. Long at 100 on
        // bar 3's open. Bar 3 is 100/108/100/106: TR 8, stop = 106 - 4 = 102. The same exit is given again
        // after every bar. Bar 4 is 106/107/99/100: its low of 99 is under 102, so the trail fires on
        // bar 4 at 102 (the open of 106 is above the stop). Started over, the stop would be gone and
        // nothing would fire on bar 4.
        [Fact]
        public void An_atr_trail_given_again_keeps_its_ratchet()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 108, 100, 106);
            Set(bars, 4, 106, 107, 99, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i >= 2) c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, null, 0.5, 1)));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((102.0, 4), (t.ExitPrice, (int)(t.ExitTime - T0).TotalHours));
        }

        // Short mirror of the ATR trail: short at 100, bar 3 is 100/100/92/94: TR 8, stop = 94 + 4 = 98.
        // Bar 4 is 94/101/93/100: high 101 reaches 98, exit at 98.
        [Fact]
        public void A_short_atr_trail_given_again_keeps_its_ratchet()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 100, 92, 94);
            Set(bars, 4, 94, 101, 93, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Sell, 1, null, null, null, null, OcaType.Cancel));
                if (i >= 2) c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, null, 0.5, 1)));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((98.0, 4), (t.ExitPrice, (int)(t.ExitTime - T0).TotalHours));
        }

        // The managed ATR form: stop 95, tp1 half at 104, trail by ATR (0.5 x TR, period 1) after the
        // first target. Bar 4 (100/105/100/104, TR 5): tp1 fills, stop to 100 then trails to 104 - 2.5 =
        // 101.5. The stop is given again unchanged each bar. Bar 5 is 103/103/101/102: low 101 is under
        // 101.5, so the rest leaves at 101.5 on bar 5.
        [Fact]
        public void An_atr_trail_after_the_first_target_given_again_keeps_its_level()
        {
            var bars = Flat(12);
            Set(bars, 4, 100, 105, 100, 104);
            Set(bars, 5, 103, 103, 101, 102);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) { c.Entry(Buy("A", 2)); c.Exit(Tp1()); }
                if (i >= 2) c.Exit(new ExitOrder("stop", "A", null, 95, new TrailSpec(null, null, 0.5, 1),
                    AfterFirstTarget: StopAdjustOnTp1.TrailByAtr));
            });

            var last = o.Trades[^1];
            Assert.Equal((101.5, 5), (last.ExitPrice, (int)(last.ExitTime - T0).TotalHours));
        }

        // An ATR trail with a different multiple is a different order and starts fresh. Same bars as the
        // first ATR test, but from bar 3 on the multiple is 2.0: the 102 stop of the 0.5 trail is not
        // carried, so bar 4's low of 99 fires nothing (the new trail's stop is 106 - 16 = 90 at best).
        [Fact]
        public void An_atr_trail_with_a_different_multiple_starts_fresh()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 108, 100, 106);
            Set(bars, 4, 106, 107, 99, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i >= 2) c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, null, i >= 3 ? 2.0 : 0.5, 1)));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal(11, (int)(t.ExitTime - T0).TotalHours);
        }

        // Three lots of the entry: qty 3, tp1 a third at 104, tp2 a third at 106, managed ATR trail
        // (0.5 x TR, period 1) after the first target, stop 95, given again every bar. Bar 4
        // (100/105/100/104, TR 5): tp1 fills, stop trails to 104 - 2.5 = 101.5. Bar 5 is 103/106/102/103
        // (TR 4, candidate 101 which does not loosen 101.5): tp2 fills at 106; the stop must stay 101.5.
        // Bar 6 is 102/102/101.2/102: its low of 101.2 is under 101.5, so the last third leaves at
        // 101.5 on bar 6. (If the second target started the stop move over, it would be 101 and hold.)
        [Fact]
        public void A_second_target_after_a_reissue_does_not_pull_the_trailed_stop_back()
        {
            var bars = Flat(12);
            Set(bars, 4, 100, 105, 100, 104);
            Set(bars, 5, 103, 106, 102, 103);
            Set(bars, 6, 102, 102, 101.2, 102);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2)
                {
                    c.Entry(Buy("A", 3));
                    c.Exit(new ExitOrder("tp1", "A", 104, null, null, 1.0 / 3));
                    c.Exit(new ExitOrder("tp2", "A", 106, null, null, 1.0 / 3));
                }
                if (i >= 2) c.Exit(new ExitOrder("stop", "A", null, 95, new TrailSpec(null, null, 0.5, 1),
                    AfterFirstTarget: StopAdjustOnTp1.TrailByAtr));
            });

            var last = o.Trades[^1];
            Assert.Equal((101.5, 6), (last.ExitPrice, (int)(last.ExitTime - T0).TotalHours));
        }
    }
}
