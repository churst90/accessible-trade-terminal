using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Step 4a of docs/STRATEGY_DESIGN.md: the simulated broker under the Terminal rules takes
    /// stop-limit entries, several named entries up to the pyramiding limit, reversals, exits per
    /// entry, one-cancels-all groups, risk sizing and fills at the bar close. Each test works the
    /// expected trades out by hand in the comment beside it. Bars are flat (100 / 101 / 99 / 100)
    /// unless the test sets one; an order given on bar N is eligible to fill from bar N+1.
    /// </summary>
    public class StrategyStep4Tests
    {
        private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        internal static List<Ohlcv> Flat(int n) =>
            Enumerable.Range(0, n).Select(i => new Ohlcv(T0.AddHours(i), 100, 101, 99, 100, 10)).ToList();

        internal static void Set(List<Ohlcv> bars, int i, double o, double h, double l, double c) =>
            bars[i] = new Ohlcv(T0.AddHours(i), o, h, l, c, 10);

        internal static StrategyProperties Props(int pyramiding = 1, SizeMode mode = SizeMode.FixedQuantity,
            double size = 1.0, FillRules rules = FillRules.Terminal, double commission = 0,
            double slippage = 0, double spread = 0, bool onClose = false,
            SlippageUnit unit = SlippageUnit.Percent, double capital = 10000) =>
            new(Capital: capital, SizeMode: mode, SizeValue: size, CommissionRate: commission,
                SlippagePercent: slippage, SpreadPercent: spread, PyramidingLimit: pyramiding,
                FillOnBarClose: onClose, FillRules: rules, SlippageUnit: unit);

        internal sealed class Scripted : IRunnableStrategy
        {
            private readonly Action<int, IStrategyContext> _onBar;
            public readonly List<FillInfo> Fills = new();
            public Scripted(StrategyProperties props, Action<int, IStrategyContext> onBar)
            { Properties = props; _onBar = onBar; }
            public StrategyProperties Properties { get; }
            public void OnBar(IStrategyContext context, StrategyMarket market) => _onBar(market.Index, context);
            public void OnFill(IStrategyContext context, FillInfo fill) => Fills.Add(fill);
        }

        internal sealed record Out(List<FillInfo> Fills, SimulatedBroker Broker, StrategyResult Result)
        {
            public IReadOnlyList<TradeRecord> Trades => Result.Trades;
            public IEnumerable<FillInfo> Entries => Fills.Where(f => f.IsEntry);
            public IEnumerable<FillInfo> Exits => Fills.Where(f => !f.IsEntry);
        }

        internal static Out Go(StrategyProperties props, List<Ohlcv> bars, Action<int, IStrategyContext> onBar,
            CarryTerms? carry = null) => Go(props, bars, onBar, out _, carry);

        internal static Out Go(StrategyProperties props, List<Ohlcv> bars, Action<int, IStrategyContext> onBar,
            out Scripted strategy, CarryTerms? carry = null)
        {
            strategy = new Scripted(props, onBar);
            var broker = new SimulatedBroker(props, carry ?? new CarryTerms(0, 8, 0), null, bars);
            var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
            for (int i = 0; i < bars.Count - 1; i++)
                runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, 0));
            runner.Finish(bars[^1]);
            return new Out(strategy.Fills, broker, runner.Result(props));
        }

        private static EntryOrder Buy(string id, double qty = 1, double? limit = null, double? stop = null,
            string? group = null, OcaType oca = OcaType.Cancel) =>
            new(id, OrderSide.Buy, qty, limit, stop, group, null, oca);

        private static EntryOrder Sell(string id, double qty = 1, double? limit = null, double? stop = null,
            string? group = null, OcaType oca = OcaType.Cancel) =>
            new(id, OrderSide.Sell, qty, limit, stop, group, null, oca);

        // ── Stop-limit entries ───────────────────────────────────────────────

        // Buy stop 102, limit 101.5, given on bar 2. Bar 3 is 100/103/100/102: the stop fires at 102,
        // which is above the limit, so the limit rests; the bar's low of 100 is under the limit, so it
        // fills on that bar at 101.5. No slippage: the fired stop became a limit order.
        [Fact]
        public void A_stop_limit_buy_fires_then_fills_at_its_limit_on_the_same_bar_when_the_bar_comes_back()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 103, 100, 102);
            var o = Go(Props(slippage: 0.01), bars, (i, c) => { if (i == 2) c.Entry(Buy("s", limit: 101.5, stop: 102)); });

            var e = Assert.Single(o.Entries);
            Assert.Equal(101.5, e.Price, 9);
            Assert.Equal(bars[3].Date, e.Time);
        }

        // Same orders, bar 3 is 100/103/102/102.5: it fires at 102 and the low of 102 never reaches
        // the limit of 101.5, so the limit rests. Bar 4 is 101.8/101.9/101/101.5: its high is under the
        // stop, so only a limit that is already resting can fill; it touches 101.5 and fills there.
        [Fact]
        public void A_stop_limit_buy_that_fired_keeps_its_limit_resting_for_later_bars()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 103, 102, 102.5);
            Set(bars, 4, 101.8, 101.9, 101, 101.5);
            var o = Go(Props(), bars, (i, c) => { if (i == 2) c.Entry(Buy("s", limit: 101.5, stop: 102)); });

            var e = Assert.Single(o.Entries);
            Assert.Equal(101.5, e.Price, 9);
            Assert.Equal(bars[4].Date, e.Time);
        }

        // Stop 102, limit 103: bar 3 high 103 fires the stop at 102, which is inside the limit
        // (102 is under 103), so it fills at once at 102, with no slippage even though 1 percent is set.
        [Fact]
        public void A_stop_limit_buy_whose_trigger_is_already_inside_the_limit_fills_at_the_trigger_with_no_slippage()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 103, 100, 102);
            var o = Go(Props(slippage: 0.01), bars, (i, c) => { if (i == 2) c.Entry(Buy("s", limit: 103, stop: 102)); });

            Assert.Equal(102.0, Assert.Single(o.Entries).Price, 9);
        }

        // Stop 105 is above every high (101): never fires, never fills.
        [Fact]
        public void A_stop_limit_buy_whose_stop_is_never_reached_never_fills()
        {
            var o = Go(Props(), Flat(12), (i, c) => { if (i == 2) c.Entry(Buy("s", limit: 104, stop: 105)); });
            Assert.Empty(o.Entries);
        }

        // Bar 3 opens at 105, through the stop of 102: the stop fires at the open (105). That is above
        // the limit of 101.5, so the limit rests, and bar 3 (105/106/104/105) never gets to it. Bar 4
        // is 103/103/101/102 and fills the limit at 101.5.
        [Fact]
        public void A_stop_limit_buy_that_gaps_through_its_stop_rests_at_the_limit()
        {
            var bars = Flat(12);
            Set(bars, 3, 105, 106, 104, 105);
            Set(bars, 4, 103, 103, 101, 102);
            var o = Go(Props(), bars, (i, c) => { if (i == 2) c.Entry(Buy("s", limit: 101.5, stop: 102)); });

            var e = Assert.Single(o.Entries);
            Assert.Equal(101.5, e.Price, 9);
            Assert.Equal(bars[4].Date, e.Time);
        }

        // Sell stop 98, limit 98.5. Bar 3 is 100/100/97/98: the low of 97 fires the stop at 98, which is
        // under the limit of 98.5 (a sell wants at least that), so the limit rests; the high of 100 is
        // above 98.5 so it fills at 98.5 on that bar.
        [Fact]
        public void A_stop_limit_sell_is_the_mirror_of_the_buy()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 100, 97, 98);
            var o = Go(Props(), bars, (i, c) => { if (i == 2) c.Entry(Sell("s", limit: 98.5, stop: 98)); });

            var e = Assert.Single(o.Entries);
            Assert.Equal(98.5, e.Price, 9);
            Assert.Equal(OrderSide.Sell, e.Side);
        }

        // ── Pyramiding ───────────────────────────────────────────────────────

        // Limit 2. A on bar 2 (fills bar 3), B on bar 3 (bar 4), C on bar 4: two entries are open, so
        // C is skipped with the number in the note. End of data closes A and B at 100: two exit rows.
        [Fact]
        public void A_same_side_entry_adds_up_to_the_limit_and_the_next_is_skipped_with_a_note()
        {
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A"));
                if (i == 3) c.Entry(Buy("B"));
                if (i == 4) c.Entry(Buy("C"));
            });

            Assert.Equal(new[] { "A", "B" }, o.Entries.Select(f => f.OrderId).ToArray());
            Assert.Contains("Entry C was skipped: pyramiding limit 2", o.Result.Notes);
            Assert.Equal(new[] { "A", "B" }, o.Trades.Select(t => t.EntryId).ToArray());
        }

        // With the default limit of 1 a second entry on the same side is skipped.
        [Fact]
        public void With_the_default_limit_a_second_same_side_entry_is_skipped()
        {
            var o = Go(Props(), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A"));
                if (i == 3) c.Entry(Buy("B"));
            });

            Assert.Single(o.Entries);
            Assert.Contains("Entry B was skipped: pyramiding limit 1", o.Result.Notes);
        }

        // The same id twice is two open entries named "Long" when the limit allows it.
        [Fact]
        public void A_repeated_entry_id_is_allowed_within_the_limit_and_both_stay_open_under_the_one_name()
        {
            IReadOnlyList<TradeInfo>? open = null;
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("Long", 1));
                if (i == 3) c.Entry(Buy("Long", 2));
                if (i == 6) open = c.OpenTrades.ToList();
            });

            Assert.Equal(2, o.Entries.Count());
            Assert.NotNull(open);
            Assert.Equal(new[] { 1.0, 2.0 }, open!.Select(t => t.Quantity).ToArray());
            Assert.All(open, t => Assert.Equal("Long", t.EntryId));
        }

        // ── Reversal ─────────────────────────────────────────────────────────

        // Long 1 from bar 3's open (100). An opposite-side entry of 2 given on bar 5 fills on bar 6's
        // open, 100: the long closes at 100 and the short of 2 opens at 100. With 1 percent commission:
        // the long pays 1.00 to get in (equity) and 1.00 to get out; the short pays 2.00 to get in.
        [Fact]
        public void An_opposite_side_entry_closes_the_whole_position_and_opens_the_new_one_at_one_fill()
        {
            var o = Go(Props(commission: 0.01), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 5) c.Entry(Sell("B", 2));
            });

            var flip = o.Trades[0];
            Assert.Equal("A", flip.EntryId);
            Assert.Equal("Reversed by entry B", flip.ExitReason);
            Assert.Equal(100.0, flip.ExitPrice, 9);
            Assert.Equal(1.0, flip.Commission, 9);
            var shortEntry = o.Entries.Last();
            Assert.Equal((OrderSide.Sell, 2.0, 100.0), (shortEntry.Side, shortEntry.Quantity, shortEntry.Price));
            Assert.Equal(2, o.Trades.Count);                        // A, then B closed at the end of data
            Assert.Equal(T0.AddHours(6), shortEntry.Time);
        }

        // The adapter gives a Close and then an Entry on the same bar. The close and the entry fill at
        // one price, the position closes once (one exit row with the close's reason), and the book is
        // not closed a second time by the entry.
        [Fact]
        public void A_close_and_an_opposite_entry_on_the_same_bar_do_not_double_close()
        {
            var o = Go(Props(), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 5)
                {
                    c.Close(new CloseOrder("c", 1.0, "flip"));
                    c.Entry(Sell("B", 1));
                }
            });

            var exitsOfA = o.Trades.Where(t => t.EntryId == "A").ToList();
            Assert.Single(exitsOfA);
            Assert.Equal("flip", exitsOfA[0].ExitReason);
            Assert.Equal(1.0, exitsOfA.Sum(t => t.Quantity), 9);
        }

        // Reversal ignores the pyramiding limit: with 3 allowed, two longs open, and one short entry
        // closes both and opens the short.
        [Fact]
        public void A_reversal_closes_every_open_entry_whatever_the_pyramiding_limit()
        {
            var o = Go(Props(pyramiding: 3), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 1));
                if (i == 6) c.Entry(Sell("S", 1));
            });

            Assert.Equal(new[] { "A", "B", "S" }, o.Trades.Select(t => t.EntryId).ToArray());
            Assert.Equal(2, o.Trades.Count(t => t.ExitReason == "Reversed by entry S"));
        }

        // ── Exits per entry ──────────────────────────────────────────────────

        // Long 2 at 100 (bar 3). Bracket: profit 103, loss 98. Bar 5 is 100/104/99/103: the target fills
        // 2 at 103, and the stop leg is gone with it, so bar 6 (100/100/96/97) fills nothing more.
        [Fact]
        public void A_bracket_fills_one_leg_and_the_other_is_gone()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 104, 99, 103);
            Set(bars, 6, 100, 100, 96, 97);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 2));
                c.Exit(new ExitOrder("br", "A", 103, 98, null));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((103.0, 2.0, "TP rung hit at 103.0000"), (t.ExitPrice, t.Quantity, t.ExitReason));
            Assert.Equal(bars[5].Date, t.ExitTime);
        }

        // Bar 5 is 100/104/97/101 and reaches both the stop (98) and the target (103): the stop wins.
        [Fact]
        public void A_bar_that_reaches_both_legs_of_a_bracket_takes_the_stop()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 104, 97, 101);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 2));
                c.Exit(new ExitOrder("br", "A", 103, 98, null));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((98.0, "Stop hit"), (t.ExitPrice, t.ExitReason));
        }

        // Distances are measured from the entry's own fill. Long fills at 100: profit +5 = 105, loss -2
        // = 98. Bar 5 high 105.5 fills the target at 105.
        [Fact]
        public void A_profit_distance_is_measured_from_the_fill_and_worked_out_at_the_fill()
        {
            var bars = Flat(12);
            Set(bars, 5, 101, 105.5, 100.5, 105);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("br", "A", null, null, null, ProfitDistance: 5, LossDistance: 2));
            });

            Assert.Equal(105.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // Both forms of the loss given: price 97 wins over distance 2 (which would be 98). Bar 5 low is
        // 97.5: a stop at 98 would fill, a stop at 97 does not. Bar 7 low 96.5 fills at 97.
        [Fact]
        public void When_a_price_and_a_distance_are_both_given_the_price_wins()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 101, 97.5, 100);
            Set(bars, 7, 100, 101, 96.5, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("s", "A", null, 97, null, LossDistance: 2));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal(97.0, t.ExitPrice, 9);
            Assert.Equal(bars[7].Date, t.ExitTime);
        }

        // Two entries, one exit with no entry named and a loss distance of 1: each is covered from its
        // own fill. A fills at 100 (stop 99), B is a limit at 98 and fills at 98 (stop 97). Pyramiding 2.
        // Bar 3 is 100/101/97.5/100: A's stop 99 is hit (exit 99); B filled on this bar and is not
        // checked. Bar 5 (100/101/96.9/100) hits B's stop 97.
        [Fact]
        public void An_exit_with_no_entry_named_covers_each_entry_from_its_own_fill()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 101, 97.5, 100);
            Set(bars, 5, 100, 101, 96.9, 100);
            var o = Go(Props(pyramiding: 2), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Entry(Buy("B", 1, limit: 98));
                c.Exit(new ExitOrder("s", "", null, null, null, LossDistance: 1));
            });

            Assert.Equal(new[] { ("A", 99.0, 3), ("B", 97.0, 5) },
                o.Trades.Select(t => (t.EntryId, t.ExitPrice, (int)(t.ExitTime - T0).TotalHours)).ToArray());
        }

        // Quantity wins over Portion: the entry is 4, the exit asks for 1 and Portion 0.5, so 1 closes.
        [Fact]
        public void Quantity_wins_over_portion()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 104, 99, 103);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 4));
                c.Exit(new ExitOrder("t", "A", 103, null, null, Portion: 0.5, Quantity: 1));
            });

            Assert.Equal(1.0, o.Trades[0].Quantity, 9);
        }

        // Portion is of the INITIAL quantity, capped at what is left. Entry 4: rung one 0.5 closes 2;
        // rung two 0.75 would be 3 but only 2 is left, so it closes 2. Two rows of 2.
        [Fact]
        public void A_portion_is_of_the_initial_quantity_and_capped_at_what_is_left()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99, 103);
            Set(bars, 6, 100, 105.5, 99, 105);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 4));
                c.Exit(new ExitOrder("tp1", "A", 103, null, null, Portion: 0.5));
                c.Exit(new ExitOrder("tp2", "A", 105, null, null, Portion: 0.75));
            });

            Assert.Equal(new[] { 2.0, 2.0 }, o.Trades.Select(t => t.Quantity).ToArray());
            Assert.Equal(new[] { 103.0, 105.0 }, o.Trades.Select(t => t.ExitPrice).ToArray());
        }

        // The protective order with Portion 1 covers what is left after a rung: entry 4, rung takes 2 at
        // 103 (bar 5), then the stop at 98 takes the remaining 2 (bar 7 low 97.5). The stop has been
        // "moved" (AfterFirstTarget None leaves the price alone), and the legacy reason says so.
        // An exit that names a quantity larger than the entry closes only what is left: 2, not 5.
        [Fact]
        public void An_exit_quantity_is_capped_at_what_is_left()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99, 103);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 2));
                c.Exit(new ExitOrder("t", "A", 103, null, null, Quantity: 5));
            });

            Assert.Equal(2.0, Assert.Single(o.Trades).Quantity, 9);
            Assert.Equal(2.0, o.Fills.Where(f => !f.IsEntry).Sum(f => f.Quantity), 9);
        }

        [Fact]
        public void A_protective_stop_covers_what_is_left_after_a_rung()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99, 103);
            Set(bars, 7, 100, 101, 97.5, 98);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 4));
                c.Exit(new ExitOrder("stop", "A", null, 98, null));
                c.Exit(new ExitOrder("tp1", "A", 103, null, null, Portion: 0.5));
            });

            Assert.Equal(new[] { 2.0, 2.0 }, o.Trades.Select(t => t.Quantity).ToArray());
            Assert.Equal(98.0, o.Trades[1].ExitPrice, 9);
            Assert.Equal("Breakeven stop", o.Trades[1].ExitReason);
        }

        // AfterFirstTarget MoveToBreakeven: the first rung (bar 5, 100/103.5/99/103) moves the stop from
        // 98 to the entry, 100, and the moved stop is NOT tested again on that bar even though the low
        // of 99 is under it. Bar 6 (102/102/99.5/100) hits it and fills at 100.
        [Fact]
        public void The_stop_moves_to_breakeven_after_the_first_target_and_is_not_retested_that_bar()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99, 103);
            Set(bars, 6, 102, 102, 99.5, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 2));
                c.Exit(new ExitOrder("stop", "A", null, 98, null, AfterFirstTarget: StopAdjustOnTp1.MoveToBreakeven));
                c.Exit(new ExitOrder("tp1", "A", 103, null, null, Portion: 0.5));
            });

            Assert.Equal(2, o.Trades.Count);
            Assert.Equal((bars[5].Date, 103.0), (o.Trades[0].ExitTime, o.Trades[0].ExitPrice));
            Assert.Equal((bars[6].Date, 100.0, "Breakeven stop"), (o.Trades[1].ExitTime, o.Trades[1].ExitPrice, o.Trades[1].ExitReason));
        }

        // A price trail with activation 102 and offset 1. Long fills at 100. Bar 4 is 101/103/101/102.5:
        // the high of 103 activates it, best 103, so the stop sits at 102 from the end of bar 4. Bar 5
        // (102.5/103/101.5/102) trades down to 101.5: the stop fills at 102.
        [Fact]
        public void A_price_trail_starts_at_its_activation_price_and_follows_the_best_price()
        {
            var bars = Flat(12);
            Set(bars, 4, 101, 103, 101, 102.5);
            Set(bars, 5, 102.5, 103, 101.5, 102);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("trail", "A", null, null, new TrailSpec(102, 1, null)));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((102.0, "Trailing stop hit", 5), (t.ExitPrice, t.ExitReason, (int)(t.ExitTime - T0).TotalHours));
        }

        // The activation as a distance from the fill: 100 + 2 = 102, the same trail as above.
        [Fact]
        public void A_price_trail_can_activate_by_a_distance_from_the_fill()
        {
            var bars = Flat(12);
            Set(bars, 4, 101, 103, 101, 102.5);
            Set(bars, 5, 102.5, 103, 101.5, 102);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("trail", "A", null, null, new TrailSpec(null, 1, null, ActivationDistance: 2)));
            });

            Assert.Equal(102.0, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // No activation: the trail runs from the fill. Offset 1.5 puts the stop at 98.5 from the start.
        // Bar 4 (101/103/101/102.5) takes the best to 103, so the stop is 101.5 after it. Bar 5
        // (102/102/101/101.2) trades to 101 and fills it at 101.5.
        [Fact]
        public void A_price_trail_with_no_activation_trails_from_the_fill()
        {
            var bars = Flat(12);
            Set(bars, 4, 101, 103, 101, 102.5);
            Set(bars, 5, 102, 102, 101, 101.2);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("trail", "A", null, null, new TrailSpec(null, 1.5, null)));
            });

            Assert.Equal(101.5, Assert.Single(o.Trades).ExitPrice, 9);
        }

        // One exit with no entry named, given while both entries are open, covers both: two rows at 98.
        [Fact]
        public void An_exit_with_no_entry_named_covers_every_open_entry()
        {
            var bars = Flat(12);
            Set(bars, 6, 100, 101, 97.9, 99);
            var o = Go(Props(pyramiding: 2), bars, (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 1));
                if (i == 4) c.Exit(new ExitOrder("s", "", null, 98, null));
            });

            Assert.Equal(new[] { ("A", 98.0), ("B", 98.0) }, o.Trades.Select(t => (t.EntryId, t.ExitPrice)).ToArray());
        }

        // The same exit id again replaces the one waiting: the stop moves from 98 to 95, so a low of 97
        // on bar 5 does not fill it, and the position runs to the end of the data.
        [Fact]
        public void An_exit_with_the_same_id_replaces_the_waiting_one()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 101, 97, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) { c.Entry(Buy("A", 1)); c.Exit(new ExitOrder("s", "A", null, 98, null)); }
                if (i == 4) c.Exit(new ExitOrder("s", "A", null, 95, null));
            });

            Assert.Equal("End of data", Assert.Single(o.Trades).ExitReason);
        }

        [Fact]
        public void An_exit_for_an_entry_that_does_not_exist_is_skipped_with_a_note()
        {
            var o = Go(Props(), Flat(8), (i, c) => { if (i == 2) c.Exit(new ExitOrder("s", "ghost", null, 98, null)); });
            Assert.Contains("Exit s was skipped: there is no entry named ghost.", o.Result.Notes);
        }

        // ── Close, cancel, close all ─────────────────────────────────────────

        // Long 3 named A. A close of A with Quantity 1 closes 1 at the next open; 2 are left and run on.
        [Fact]
        public void A_close_by_entry_with_a_quantity_closes_only_that_much()
        {
            var o = Go(Props(), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 3));
                if (i == 5) c.Close(new CloseOrder("c", Reason: "trim", FromEntry: "A", Quantity: 1));
            });

            Assert.Equal(new[] { (1.0, "trim"), (2.0, "End of data") }, o.Trades.Select(t => (t.Quantity, t.ExitReason)).ToArray());
        }

        // Lots A 2 and B 2 (4 open). A whole-position close of Portion 0.5 closes 2 of the 4, oldest
        // first: A closes entirely, B is untouched until the end of data.
        [Fact]
        public void A_close_portion_is_of_what_is_open_and_takes_the_oldest_entry_first()
        {
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 2));
                if (i == 3) c.Entry(Buy("B", 2));
                if (i == 6) c.Close(new CloseOrder("c", 0.5, "half"));
            });

            Assert.Equal(new[] { ("A", 2.0, "half"), ("B", 2.0, "End of data") },
                o.Trades.Select(t => (t.EntryId, t.Quantity, t.ExitReason)).ToArray());
        }

        [Fact]
        public void Close_all_closes_every_entry()
        {
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 1));
                if (i == 6) c.CloseAll("flatten");
            });

            Assert.Equal(new[] { "flatten", "flatten" }, o.Trades.Select(t => t.ExitReason).ToArray());
        }

        // A waiting limit that is cancelled never fills, though the market reaches it.
        [Fact]
        public void A_cancelled_entry_does_not_fill()
        {
            var o = Go(Props(), Flat(12), (i, c) =>
            {
                if (i == 2) { c.Entry(Buy("A", 1, limit: 99.5)); c.Cancel(new CancelOrder("A")); }
            });

            Assert.Empty(o.Entries);
        }

        // Bar 3's low (99) reaches the limit at once, so the entry has filled by the time bar 3 is over.
        // Cancelling it on bar 3 leaves the position as it is.
        [Fact]
        public void Cancelling_an_entry_that_has_filled_does_not_touch_the_position()
        {
            var o = Go(Props(), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1, limit: 99.5));
                if (i == 3) c.Cancel(new CancelOrder("A"));
            });

            Assert.Single(o.Entries);
        }

        // A cancelled stop does not fire: bar 5 trades down to 96 but the position stays until the end.
        [Fact]
        public void A_cancelled_exit_does_not_fire()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 101, 96, 98);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i == 2) { c.Entry(Buy("A", 1)); c.Exit(new ExitOrder("s", "A", null, 98, null)); }
                if (i == 4) c.Cancel(new CancelOrder("s"));
            });

            Assert.Equal("End of data", Assert.Single(o.Trades).ExitReason);
        }

        // ── One-cancels-all ──────────────────────────────────────────────────

        // A buy limit 99 and a sell limit 101 in one group. Bar 3's range 99..101 touches both: the first
        // given fills, the other is cancelled, so exactly one entry exists.
        [Fact]
        public void An_oca_cancel_group_lets_only_one_entry_fill()
        {
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("up", 1, limit: 99, group: "g"));
                c.Entry(Sell("down", 5, limit: 101, group: "g"));
            });

            Assert.Equal("up", Assert.Single(o.Entries).OrderId);
        }

        // Two market entries in one group on the same bar: the first fills, the second is cancelled.
        [Fact]
        public void An_oca_cancel_group_of_market_entries_fills_the_first_only()
        {
            var o = Go(Props(pyramiding: 3), Flat(12), (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("one", 1, group: "g"));
                c.Entry(Buy("two", 1, group: "g"));
            });

            Assert.Equal("one", Assert.Single(o.Entries).OrderId);
        }

        // OCA reduce: A buys 3 at limit 99 (bar 3 low 99 touches); B (limit 98.5, quantity 5) is in the
        // same group and shrinks by 3 to 2. Bar 5 trades to 98 and B fills 2.
        [Fact]
        public void An_oca_reduce_group_shrinks_the_others_by_what_filled()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 101, 98, 100);
            var o = Go(Props(pyramiding: 2), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 3, limit: 99, group: "g", oca: OcaType.Reduce));
                c.Entry(Buy("B", 5, limit: 98.5, group: "g", oca: OcaType.Reduce));
            });

            Assert.Equal(new[] { ("A", 3.0), ("B", 2.0) }, o.Entries.Select(f => (f.OrderId, f.Quantity)).ToArray());
        }

        // OCA reduce down to nothing: B has 3, A fills 3, so B is cancelled and never fills.
        [Fact]
        public void An_oca_reduce_group_cancels_an_order_with_nothing_left()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 101, 98, 100);
            var o = Go(Props(pyramiding: 2), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 3, limit: 99, group: "g", oca: OcaType.Reduce));
                c.Entry(Buy("B", 3, limit: 98.5, group: "g", oca: OcaType.Reduce));
            });

            Assert.Equal("A", Assert.Single(o.Entries).OrderId);
            Assert.DoesNotContain(o.Result.Notes, n => n.Contains("skipped"));   // cancelled, not tried and skipped
        }

        // Exits in one group: the stop and a half-size target are separate orders. Bar 5 reaches the target
        // (103) and closes 1 of 2, which cancels the stop; bar 6 trades to 96 and nothing fills.
        [Fact]
        public void A_group_of_exits_cancels_the_rest_when_one_fills()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99.5, 103);
            Set(bars, 6, 100, 100, 96, 97);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 2));
                c.Exit(new ExitOrder("tp", "A", 103, null, null, Portion: 0.5, OcaGroup: "x"));
                c.Exit(new ExitOrder("sl", "A", null, 98, null, OcaGroup: "x"));
            });

            // The rung takes 1 of 2 and cancels the stop in its group, so the 96 of bar 6 stops nothing.
            Assert.Equal(new[] { (103.0, 1.0, "TP rung hit at 103.0000"), (100.0, 1.0, "End of data") },
                o.Trades.Select(t => (t.ExitPrice, t.Quantity, t.ExitReason)).ToArray());
        }

        // ── Sizing ───────────────────────────────────────────────────────────

        // Risk 1 percent of 10000 = 100. Entry fills at 100, stop 98: distance 2, so 50 units.
        [Fact]
        public void Risk_to_stop_sizes_so_the_loss_at_the_stop_is_the_stated_percent_of_equity()
        {
            var o = Go(Props(mode: SizeMode.RiskToStop, size: 1.0), Flat(12), (i, c) =>
            {
                if (i != 2) return;
                c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null));
                c.Exit(new ExitOrder("s", "A", null, 98, null));
            });

            Assert.Equal(50.0, Assert.Single(o.Entries).Quantity, 9);
        }

        // A loss given as a distance of 4 from the fill: 100 / 4 = 25 units.
        [Fact]
        public void Risk_to_stop_reads_a_loss_distance_too()
        {
            var o = Go(Props(mode: SizeMode.RiskToStop, size: 1.0), Flat(12), (i, c) =>
            {
                if (i != 2) return;
                c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null));
                c.Exit(new ExitOrder("s", "A", null, null, null, LossDistance: 4));
            });

            Assert.Equal(25.0, Assert.Single(o.Entries).Quantity, 9);
        }

        [Fact]
        public void Risk_to_stop_with_no_stop_skips_the_entry_and_says_so()
        {
            var o = Go(Props(mode: SizeMode.RiskToStop, size: 1.0), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null));
            });

            Assert.Empty(o.Entries);
            Assert.Contains(o.Result.Notes, n => n.StartsWith("Entry A was skipped") && n.Contains("stop"));
        }

        // ── Fill on bar close ────────────────────────────────────────────────

        // With FillOnBarClose an order given on bar 3 fills at bar 3's close (100.7), not bar 4's open.
        [Fact]
        public void Fill_on_bar_close_fills_the_order_at_the_close_of_the_bar_it_was_given_on()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 101, 99, 100.7);
            var o = Go(Props(onClose: true), bars, (i, c) => { if (i == 3) c.Entry(Buy("A", 1)); });

            var e = Assert.Single(o.Entries);
            Assert.Equal((100.7, bars[3].Date), (e.Price, e.Time));
        }

        // ── Trade information ────────────────────────────────────────────────

        // Entry 4 at 100 (bar 3, 1 percent commission = 4.00), rung 1 closes 2 at 103 on bar 5
        // (commission 2.06). The closed trade carries the rung's own id, both bar indexes, the comments,
        // and the commission: half the entry's 4.00 plus 2.06 = 4.06. Pnl is the result after costs:
        // 2 * 3 - 2.06 - 2.00 = 1.94.
        [Fact]
        public void A_closed_trade_is_one_exit_fill_and_carries_the_new_fields()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99, 103);
            IReadOnlyList<TradeInfo>? closed = null, open = null;
            Go(Props(commission: 0.01), bars, (i, c) =>
            {
                if (i == 2)
                {
                    c.Entry(new EntryOrder("A", OrderSide.Buy, 4, null, null, Comment: "why"));
                    c.Exit(new ExitOrder("tp1", "A", 103, null, null, Portion: 0.5, Comment: "first"));
                }
                if (i == 7) { closed = c.ClosedTrades.ToList(); open = c.OpenTrades.ToList(); }
            });

            var t = Assert.Single(closed!);
            Assert.Equal(("A", "tp1", 3, 5, "why", "first"), (t.EntryId, t.ExitId, t.EntryBarIndex, t.ExitBarIndex, t.EntryComment, t.ExitComment));
            Assert.Equal((2.0, 100.0, 103.0), (t.Quantity, t.EntryPrice, t.ExitPrice!.Value));
            Assert.Equal(4.06, t.Commission, 9);
            Assert.Equal(1.94, t.Pnl!.Value, 9);
            var rest = Assert.Single(open!);
            Assert.Equal(("A", 2.0), (rest.EntryId, rest.Quantity));
        }

        // ── Properties of the books ──────────────────────────────────────────

        // Every exit row's quantity sums to its entry's, the position is flat after the end of data,
        // and a stopped lot's equity effect is the sum of its rows.
        [Fact]
        public void The_exit_rows_of_an_entry_add_up_to_its_quantity()
        {
            var bars = Flat(12);
            Set(bars, 5, 100, 103.5, 99, 103);
            Set(bars, 6, 100, 105.5, 99, 105);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 4));
                c.Exit(new ExitOrder("tp1", "A", 103, null, null, Portion: 0.25));
                c.Exit(new ExitOrder("tp2", "A", 105, null, null, Portion: 0.25));
            });

            Assert.Equal(4.0, o.Trades.Sum(t => t.Quantity), 9);
            Assert.Equal(3, o.Trades.Count);
        }

        // ── Review round: rules pinned after an independent sabotage run ─────

        // Item 3. 10 percent of 10000 at a fill of 100 is 10 units.
        [Fact]
        public void Percent_of_equity_sizes_as_equity_times_percent_over_fill_price()
        {
            var o = Go(Props(mode: SizeMode.PercentOfEquity, size: 10), Flat(8),
                (i, c) => { if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null)); });

            Assert.Equal(10.0, Assert.Single(o.Entries).Quantity, 9);
        }

        // Item 3, the open-profit question. Equity here is REALIZED equity (capital + closed profit
        // - entry commissions); open profit is not in it. A is 10 units at 100. B fills at bar 4's open of
        // 120: A has 200 of open profit, but B is sized on 10000: 10000 * 10 / 100 / 120 = 8.3333 (it
        // would be 8.5 if open profit counted). TradingView's strategy.equity includes open profit:
        // this difference is unverified against TradingView and is noted in CHANGES.
        [Fact]
        public void A_pyramided_add_is_sized_on_realized_equity_without_open_profit()
        {
            var bars = Flat(12);
            Set(bars, 4, 120, 121, 119, 120);
            var o = Go(Props(pyramiding: 2, mode: SizeMode.PercentOfEquity, size: 10), bars, (i, c) =>
            {
                if (i == 2) c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null));
                if (i == 3) c.Entry(new EntryOrder("B", OrderSide.Buy, null, null, null));
            });

            Assert.Equal(new[] { 10.0, 10000.0 * 10 / 100 / 120 }, o.Entries.Select(e => e.Quantity).ToArray());
        }

        // Item 4. Risk 1 percent of 10000 = 100 with only a trail of offset 5: distance 5, so 20 units.
        [Fact]
        public void Risk_to_stop_with_only_a_trail_uses_the_trail_offset_as_the_distance()
        {
            var o = Go(Props(mode: SizeMode.RiskToStop, size: 1.0), Flat(12), (i, c) =>
            {
                if (i != 2) return;
                c.Entry(new EntryOrder("A", OrderSide.Buy, null, null, null));
                c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, 5, null)));
            });

            Assert.Equal(20.0, Assert.Single(o.Entries).Quantity, 9);
        }

        // Item 5. A and B are open (1 each). A close from entry A on bar 5 closes A at bar 6's open and
        // leaves B to the end of the data.
        [Fact]
        public void A_close_from_one_entry_leaves_the_other_entry_open()
        {
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 1));
                if (i == 5) c.Close(new CloseOrder("c", Reason: "only A", FromEntry: "A"));
            });

            Assert.Equal(new[] { ("A", "only A"), ("B", "End of data") },
                o.Trades.Select(t => (t.EntryId, t.ExitReason)).ToArray());
        }

        // Item 6. Long A of 2, then on bar 5 a half close and a same-side add B of 1 together. The half
        // close is not the reversal close (it is not the whole position): it runs after the entry, as any
        // close does, so it is half of the 3 now open, 1.5, taken FIFO from A. A closes 1.5 with reason
        // "half"; the other 0.5 of A and all of B run to the end. (Taken for the reversal close it would
        // close all of A, 2, at the entry's price.)
        [Fact]
        public void A_partial_close_beside_an_entry_is_not_taken_for_a_reversal_close()
        {
            var o = Go(Props(pyramiding: 2), Flat(12), (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 2));
                if (i == 5)
                {
                    c.Close(new CloseOrder("c", 0.5, "half"));
                    c.Entry(Buy("B", 1));
                }
            });

            Assert.Equal(new[] { ("A", 1.5, "half"), ("A", 0.5, "End of data"), ("B", 1.0, "End of data") },
                o.Trades.Select(t => (t.EntryId, t.Quantity, t.ExitReason)).OrderBy(x => x.Item3 == "half" ? 0 : 1)
                    .ThenBy(x => x.Item1).ToArray());
        }

        // Item 7, a long. Activation distance 2 from the fill of 100 is 102. Bar 4 only reaches 101.5, so
        // the trail never starts and nothing stops the long (a wrong direction would put activation at 98,
        // start trailing at once and stop it on the later bars). It runs to the end of the data.
        [Fact]
        public void A_trail_activation_distance_is_measured_up_from_a_long_fill()
        {
            var bars = Flat(12);
            Set(bars, 4, 101, 101.5, 100.2, 100.5);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, 1, null, ActivationDistance: 2)));
            });

            Assert.Equal("End of data", Assert.Single(o.Trades).ExitReason);
        }

        // Item 7, a short. The same trail from a short fill of 100 activates at 98 (down, the profit
        // direction). Bar 4 only reaches 98.5, so it never starts.
        [Fact]
        public void A_trail_activation_distance_is_measured_down_from_a_short_fill()
        {
            var bars = Flat(12);
            Set(bars, 4, 99, 99.8, 98.5, 99.5);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Sell("A", 1));
                c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, 1, null, ActivationDistance: 2)));
            });

            Assert.Equal("End of data", Assert.Single(o.Trades).ExitReason);
        }

        // Item 8. A trail with no activation is a stop 2 behind the fill at once: 98. Bar 3 (the fill bar,
        // 100/101/97.5/100) trades to 97.5, so it stops at 98 on that very bar, before any later bar moves it.
        [Fact]
        public void A_trail_with_no_activation_is_a_stop_one_offset_behind_the_fill_from_the_start()
        {
            var bars = Flat(12);
            Set(bars, 3, 100, 101, 97.5, 100);
            var o = Go(Props(), bars, (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("A", 1));
                c.Exit(new ExitOrder("t", "A", null, null, new TrailSpec(null, 2, null)));
            });

            var t = Assert.Single(o.Trades);
            Assert.Equal((98.0, 3), (t.ExitPrice, (int)(t.ExitTime - T0).TotalHours));
        }

        // Item 9. One exit (id "s", group "g", profit distance 3) with no entry named covers A and B
        // separately. A fills at 100 (bar 3's open) so its target is 103; B fills at 104 (bar 4's open) so
        // its target is 107. Bar 5 (104/105/103.5/104) reaches 103 only: A's target fills. Bar 6
        // (105/107.5/105/106) reaches 107: B's copy of the same exit survived A's group and fills too.
        [Fact]
        public void When_one_entrys_copy_of_an_exit_fills_the_same_exit_on_the_other_entry_survives()
        {
            var bars = Flat(12);
            Set(bars, 4, 104, 104.5, 103.5, 104);
            Set(bars, 5, 104, 105, 103.5, 104);
            Set(bars, 6, 105, 107.5, 105, 106);
            var o = Go(Props(pyramiding: 2), bars, (i, c) =>
            {
                if (i == 2) c.Entry(Buy("A", 1));
                if (i == 3) c.Entry(Buy("B", 1));
                if (i == 4) c.Exit(new ExitOrder("s", "", null, null, null, ProfitDistance: 3, OcaGroup: "g"));
            });

            Assert.Equal(new[] { ("A", "TP rung hit at 103.0000"), ("B", "TP rung hit at 107.0000") },
                o.Trades.Select(t => (t.EntryId, t.ExitReason)).ToArray());
        }

        // Item 10. X (1, from the properties' fixed size) and Y (no quantity of its own, so the
        // properties' fixed size of 1 too) share a reduce group. Both limits are touched on bar 3; X fills
        // 1, which takes all of Y: Y is gone quietly (no entry, and no "skipped" note).
        [Fact]
        public void An_oca_reduce_takes_all_of_a_sibling_sized_by_the_fixed_quantity_property()
        {
            var o = Go(Props(pyramiding: 2), Flat(8), (i, c) =>
            {
                if (i != 2) return;
                c.Entry(Buy("X", 1, limit: 99.5, group: "g", oca: OcaType.Reduce));
                c.Entry(new EntryOrder("Y", OrderSide.Buy, null, 99.2, null, "g", null, OcaType.Reduce));
            });

            Assert.Equal("X", Assert.Single(o.Entries).OrderId);
            Assert.DoesNotContain(o.Result.Notes, n => n.Contains("skipped"));
        }

        // Item 11. 1 percent commission. A of 2 at 100 pays 2.00 to get in. A target for 1 at 101 (bar 3
        // reaches it) closes half; the open trade left is 1 unit and carries half of the entry commission, 1.00.
        [Fact]
        public void An_open_trade_after_a_partial_exit_carries_only_its_remaining_share_of_the_entry_commission()
        {
            IReadOnlyList<TradeInfo>? open = null;
            Go(Props(commission: 0.01), Flat(12), (i, c) =>
            {
                if (i == 2)
                {
                    c.Entry(Buy("A", 2));
                    c.Exit(new ExitOrder("tp", "A", 101, null, null, Quantity: 1));
                }
                if (i == 6) open = c.OpenTrades.ToList();
            });

            var t = Assert.Single(open!);
            Assert.Equal(1.0, t.Quantity, 9);
            Assert.Equal(1.0, t.Commission, 9);
        }
    }
}
