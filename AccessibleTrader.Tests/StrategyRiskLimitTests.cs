using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// docs/STRATEGY_DESIGN.md section 7.2 items 21 to 23: the loss limit for the day, the drawdown limit
    /// and zero equity with a percent-of-equity limit. Every number is worked out by hand in the comment
    /// beside the test. Bars are 6 hours apart, so four bars make a UTC day: bars 0 to 3 are day one, bars
    /// 4 to 7 day two. Flat bars are 100 / 101 / 99 / 100; one lot is traded; capital is 10000.
    /// </summary>
    public class StrategyRiskLimitTests
    {
        private const string DayLabel = "Close Position (Max intraday Loss)";
        private const string DrawdownLabel = "Close Position (Max Drawdown)";
        private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        private static List<Ohlcv> Flat(int n) =>
            Enumerable.Range(0, n).Select(i => new Ohlcv(T0.AddHours(6 * i), 100, 101, 99, 100, 10)).ToList();

        private static void Set(List<Ohlcv> bars, int i, double o, double h, double l, double c) =>
            bars[i] = new Ohlcv(T0.AddHours(6 * i), o, h, l, c, 10);

        private static StrategyProperties Props(FillRules rules = FillRules.TradingView, double capital = 10000,
            SizeMode mode = SizeMode.FixedQuantity, double size = 1.0) =>
            StrategyStep4Tests.Props(rules: rules, capital: capital, mode: mode, size: size);

        private static EntryOrder Buy(string id = "L") => new(id, OrderSide.Buy, 1, null, null);
        private static EntryOrder Sell(string id = "S") => new(id, OrderSide.Sell, 1, null, null);

        private static StrategyResult Run(StrategyProperties props, List<Ohlcv> bars,
            Action<int, IStrategyContext> onBar, TimeZoneInfo? zone = null, RiskLimit? limit = null,
            RiskLimit? drawdown = null)
        {
            var strategy = new StrategyStep4Tests.Scripted(props, (i, ctx) =>
            {
                if (limit != null) ctx.SetRiskLimit(limit);
                if (drawdown != null) ctx.SetRiskLimit(drawdown);
                onBar(i, ctx);
            });
            var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), null, bars, zone);
            var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
            for (int i = 0; i < bars.Count - 1; i++)
                runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
            runner.Finish(bars[^1]);
            return runner.Result(props);
        }

        private static RiskLimit Day(double value, RiskLimitUnit unit = RiskLimitUnit.Cash) =>
            new(RiskLimitKind.MaxIntradayLoss, value, unit);

        private static RiskLimit Drawdown(double value, RiskLimitUnit unit = RiskLimitUnit.Cash) =>
            new(RiskLimitKind.MaxDrawdown, value, unit);

        // ── The loss limit for the day ───────────────────────────────────────

        // Buy on bar 0 fills at bar 1's open (100). Bar 2 is 100 / 101 / 93 / 95: the high is the nearer
        // extreme, so the path is 100, 101, 93, 95. The limit is 5 and the price passes it on the way down,
        // but only path points are looked at: the first one under it is the low, 93, a loss of 7. The position
        // closes there. A buy given on bar 3 (the same day) is dropped, and one given on bar 5 (the next
        // day) fills at bar 6's open.
        [Fact]
        public void The_loss_limit_closes_at_the_first_path_point_past_it_and_halts_the_day()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var result = Run(Props(), bars, (i, c) =>
            {
                if (i == 0 || i == 3 || i == 5) c.Entry(Buy(i == 3 ? "Dropped" : "L"));
            }, limit: Day(5));

            Assert.Equal(2, result.Trades.Count);
            var first = result.Trades[0];
            Assert.Equal(T0.AddHours(6), first.EntryTime);
            Assert.Equal(93, first.ExitPrice, 9);
            Assert.Equal(-7, first.Pnl, 9);
            Assert.Equal(DayLabel, first.ExitReason);
            Assert.Equal(DayLabel, first.ExitId);
            Assert.DoesNotContain(result.Trades, t => t.EntryId == "Dropped");
            Assert.Equal(T0.AddHours(36), result.Trades[1].EntryTime);   // bar 6: the next day resumes
        }

        // The same bars with no limit set: the position stays open through the dip, so the limit is what
        // closed it above.
        [Fact]
        public void Without_a_limit_the_same_dip_changes_nothing()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var result = Run(Props(), bars, (i, c) => { if (i == 0) c.Entry(Buy()); });
            Assert.Single(result.Trades);
            Assert.NotEqual(DayLabel, result.Trades[0].ExitReason);
        }

        // Day one books +100 (bought at bar 1's open, 100; the close given on bar 1 fills at bar 2's open,
        // 200), so day two starts with equity 10100. A percent limit of 0.1 is 10.10 of that, not 10.00 of the capital.
        // On day two a lot bought at 100 falls to 89.95 (a loss of 10.05): over 10.00 but under 10.10, so
        // the day is NOT halted. Measured from the starting capital it would be.
        [Fact]
        public void A_percent_limit_counts_from_the_equity_at_the_start_of_the_day()
        {
            var bars = Flat(12);
            Set(bars, 2, 320, 321, 319, 320);   // the close given on bar 1 fills at this open: +100
            Set(bars, 5, 100, 101, 89.95, 100);
            var result = Run(Props(), bars, (i, c) =>
            {
                if (i == 0 || i == 4) c.Entry(Buy());
                if (i == 1) c.CloseAll();
            }, limit: Day(0.1, RiskLimitUnit.PercentOfEquity));

            var day2 = result.Trades.Last();
            Assert.Equal(T0.AddHours(30), day2.EntryTime);                 // bar 5 open
            Assert.NotEqual(DayLabel, day2.ExitReason);                    // 10.05 < 10.10: no halt
        }

        // The mirror image: the limit is 10.00 of day-start equity when day one ends flat (equity 10000),
        // and the same 10.05 loss halts the day.
        [Fact]
        public void A_percent_limit_halts_when_the_loss_passes_it()
        {
            var bars = Flat(8);
            Set(bars, 5, 100, 101, 89.95, 100);
            var result = Run(Props(), bars, (i, c) => { if (i == 4) c.Entry(Buy()); },
                limit: Day(0.1, RiskLimitUnit.PercentOfEquity));
            Assert.Single(result.Trades);
            Assert.Equal(DayLabel, result.Trades[0].ExitReason);
            Assert.Equal(89.95, result.Trades[0].ExitPrice, 9);
        }

        // Capital 100, half a lot sold short at 100 and carried into day two. Day two opens at 320: the open
        // loss is 110, so the day starts with equity -10 and the limit is not checked that day. The price
        // then rises to 330 (5 more against the position, the cash limit of 5): no halt, the position stays.
        // With the day's start above zero the same move would have closed it.
        [Fact]
        public void The_limit_is_not_checked_on_a_day_that_starts_with_no_equity()
        {
            var bars = Flat(8);
            Set(bars, 4, 320, 321, 319, 320);
            Set(bars, 5, 320, 330, 319, 330);
            var short50 = new EntryOrder("S", OrderSide.Sell, 0.5, null, null);
            var result = Run(Props(capital: 100), bars, (i, c) =>
            {
                if (i == 0) c.Entry(short50);
                if (i >= 3) c.SetRiskLimit(Day(5));
            });
            Assert.DoesNotContain(result.Trades, t => t.ExitReason == DayLabel);
        }

        // Check B. A lot bought on day one is carried over; day two opens at 110 so the day's base is
        // 10000 + 10 = 10010. Bar 4 stays flat at 110. A close given on bar 4 fills at bar 5's open, 101:
        // the lot ends at +1, closed equity 10001. That fill is not the first bar of the day, and the closed
        // equity BEFORE it (10000) is 10 below the base: it reaches the limit of 10 (after it, 9, would not).
        // The price never went past the limit with a position open (110 down to 109 is a loss of 1), so only
        // check B can halt
        // the day here. A buy given on bar 5 is dropped; the same run without the check lets it fill.
        [Fact]
        public void A_closing_fill_with_the_stale_equity_under_the_limit_halts_the_day()
        {
            var result = CheckBRun(closeOnBar: 4);
            Assert.DoesNotContain(result.Trades, t => t.EntryId == "Later");
        }

        // The same close one bar earlier, given on bar 3, fills at bar 4's open: the FIRST bar of the day,
        // where the base was just taken, so check B is skipped and the later buy stands.
        [Fact]
        public void Check_B_is_skipped_for_a_fill_at_the_open_of_the_days_first_bar()
        {
            var result = CheckBRun(closeOnBar: 3);
            Assert.Contains(result.Trades, t => t.EntryId == "Later");
        }

        private static StrategyResult CheckBRun(int closeOnBar)
        {
            var bars = Flat(12);
            Set(bars, 4, 110, 111, 109, 110);
            Set(bars, 5, 101, 102, 100, 101);
            return Run(Props(), bars, (i, c) =>
            {
                if (i == 0) c.Entry(Buy());
                if (i == closeOnBar) c.CloseAll();
                if (i == 5) c.Entry(Half("Later"));
            }, limit: Day(10));
        }

        // ── The drawdown limit ───────────────────────────────────────────────

        // Fills are at the next bar's open, set below: buy 100, reverse to a short at 150 (the long made
        // +50: closed equity 10050, the peak), reverse to a long at 190 (the short lost 40: drawdown 40).
        // With a limit of 40 that reversal's closing fill reaches it: the new long, opened at 190 a moment
        // ago, closes at once at 190 with no result and the drawdown label, and the run takes no more orders.
        [Fact]
        public void The_drawdown_limit_closes_the_new_position_of_a_reversal_and_stops_the_run_for_good()
        {
            var result = Run(Props(), ReversalBars(), ReversalScript(), drawdown: Drawdown(40));
            Assert.Equal(3, result.Trades.Count);
            Assert.Equal(-40, result.Trades[1].Pnl, 9);
            var stop = result.Trades[2];
            Assert.Equal(DrawdownLabel, stop.ExitReason);
            Assert.Equal(190, stop.ExitPrice, 9);
            Assert.Equal(0, stop.Pnl, 9);
            Assert.Contains(result.Notes, n => n.Contains("drawdown limit"));
        }

        // One unit under the limit the same run goes on: the later orders fill.
        [Fact]
        public void A_drawdown_under_the_limit_changes_nothing()
        {
            var result = Run(Props(), ReversalBars(), ReversalScript(), drawdown: Drawdown(41));
            Assert.DoesNotContain(result.Trades, t => t.ExitReason == DrawdownLabel);
            Assert.True(result.Trades.Count >= 4);
        }

        // The drawdown is measured from the highest CLOSED equity (10050), as a share of that peak: 0.39
        // percent of it is 39.195, which 40 reaches; 0.5 percent is 50.25, which it does not.
        [Fact]
        public void A_percent_drawdown_is_a_share_of_the_peak()
        {
            var over = Run(Props(), ReversalBars(), ReversalScript(), drawdown: Drawdown(0.39, RiskLimitUnit.PercentOfEquity));
            Assert.Contains(over.Trades, t => t.ExitReason == DrawdownLabel);
            var under = Run(Props(), ReversalBars(), ReversalScript(), drawdown: Drawdown(0.4, RiskLimitUnit.PercentOfEquity));
            Assert.DoesNotContain(under.Trades, t => t.ExitReason == DrawdownLabel);   // 40.20 of the peak; 40.00 of the capital would fire
        }

        // A plain close that reaches the limit leaves nothing to close: the run simply takes no more orders.
        [Fact]
        public void A_closing_fill_that_reaches_the_drawdown_limit_stops_later_entries()
        {
            var bars = Flat(12);
            Set(bars, 2, 60, 61, 59, 60);   // the long bought at 100 closes at 60: -40 against a peak of 10000
            var result = Run(Props(), bars, (i, c) =>
            {
                if (i == 0 || i >= 3) c.Entry(Buy("L" + i));
                if (i == 1) c.CloseAll();
            }, drawdown: Drawdown(40));
            Assert.Single(result.Trades);
            Assert.Contains(result.Notes, n => n.Contains("drawdown limit"));
        }

        private static List<Ohlcv> ReversalBars()
        {
            var bars = Flat(12);
            Set(bars, 2, 150, 151, 149, 150);
            Set(bars, 3, 190, 191, 189, 190);
            for (int i = 4; i < 12; i++) Set(bars, i, 190, 191, 189, 190);
            return bars;
        }

        private static Action<int, IStrategyContext> ReversalScript() => (i, c) =>
        {
            if (i == 0) c.Entry(Buy("L"));
            if (i == 1) c.Entry(Sell("S"));
            if (i == 2) c.Entry(Buy("L2"));
            if (i == 5 || i == 8) c.Entry(Sell("S" + i));
        };

        // ── Terminal rules ───────────────────────────────────────────────────

        // Under the Terminal rules the path is the bar's open, the extreme that hurts the position, and the
        // close: the same low a stop is tested against. The long closes at the low (93) with plain words.
        [Fact]
        public void Terminal_rules_close_at_the_bar_extreme_with_plain_words()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var result = Run(Props(FillRules.Terminal), bars, (i, c) => { if (i == 0) c.Entry(Buy()); }, limit: Day(5));
            Assert.Equal(93, result.Trades[0].ExitPrice, 9);
            Assert.Equal("Closed: daily loss limit reached", result.Trades[0].ExitReason);
        }

        [Fact]
        public void Terminal_rules_say_the_drawdown_limit_in_plain_words()
        {
            var result = Run(Props(FillRules.Terminal), ReversalBars(), ReversalScript(), drawdown: Drawdown(40));
            Assert.Contains(result.Trades, t => t.ExitReason == "Closed: drawdown limit reached");
        }

        // ── Latest call wins, the zone, zero equity ──────────────────────────

        // Pine calls the function on every bar. A later call replaces the earlier one of its kind, and a
        // value of zero takes it away: the dip that closed the position above now leaves it open.
        [Fact]
        public void The_latest_call_of_each_kind_wins_and_zero_removes_it()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var result = Run(Props(), bars, (i, c) =>
            {
                if (i == 0) c.Entry(Buy());
                c.SetRiskLimit(Day(5));
                if (i >= 1) c.SetRiskLimit(Day(0));
            });
            Assert.DoesNotContain(result.Trades, t => t.ExitReason == DayLabel);
            var wider = Run(Props(), bars, (i, c) =>
            {
                if (i == 0) c.Entry(Buy());
                c.SetRiskLimit(Day(5));
                c.SetRiskLimit(Day(50));
            });
            Assert.DoesNotContain(wider.Trades, t => t.ExitReason == DayLabel);
        }

        // The day is the calendar day in the day zone. In UTC+6 a new day starts at UTC 18:00, which is bar
        // 3: the buy given on bar 3 is on a NEW day after the halt on bar 2, so it fills; in UTC it would be
        // dropped (see the first test).
        [Fact]
        public void The_day_zone_decides_where_the_day_ends()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            Action<int, IStrategyContext> script = (i, c) =>
            {
                if (i == 0) c.Entry(Buy());
                if (i == 3) c.Entry(Buy("Next"));
            };
            var utc = Run(Props(), bars, script, limit: Day(5));
            Assert.DoesNotContain(utc.Trades, t => t.EntryId == "Next");
            var plus6 = Run(Props(), bars, script, TimeZoneInfo.CreateCustomTimeZone("plus6", TimeSpan.FromHours(6), "plus6", "plus6"),
                limit: Day(5));
            Assert.Contains(plus6.Trades, t => t.EntryId == "Next");
        }

        // The same day zone given on the limit (a Pine script's symbol zone, an outline's market clock)
        // instead of to the broker: the run's own day turns at UTC 18:00 just the same.
        [Fact]
        public void A_limit_that_names_its_day_zone_moves_the_day_like_the_brokers_own()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var plus6 = TimeZoneInfo.CreateCustomTimeZone("plus6", TimeSpan.FromHours(6), "plus6", "plus6");
            var result = Run(Props(), bars, (i, c) =>
            {
                if (i == 0) c.Entry(Buy());
                if (i == 3) c.Entry(Buy("Next"));
            }, limit: Day(5) with { DayZone = plus6 });
            Assert.Contains(result.Trades, t => t.EntryId == "Next");
        }

        // A strategy that gives the same entry on every bar of a halted day leaves one note, not one a bar.
        [Fact]
        public void An_entry_given_again_on_every_halted_bar_is_noted_once()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var result = Run(Props(), bars, (i, c) =>
            {
                if (i == 0) c.Entry(Buy());
                if (i is 2 or 3) c.Entry(Buy("Again"));
            }, limit: Day(5));
            Assert.DoesNotContain(result.Trades, t => t.EntryId == "Again");
            Assert.Single(result.Notes, n => n.Contains("Entry Again was dropped"));
        }

        // Capital 100, pyramiding 2: A and B are half a lot each, sold short at 100 (50 apiece). A closes at
        // 320 (the bar 3 open), a loss of 110, so closed equity is -10 while B is still open. With a percent-of-equity limit set
        // (here a drawdown limit of 500 percent, which never fires by itself) the run is over once equity
        // is at or below zero: B closes at the close of the bar after (bar 4) and no later order is taken.
        // Without any limit nothing of the kind happens: B stays open to the end of the data.
        [Fact]
        public void Zero_equity_with_a_percent_limit_closes_what_is_open_and_stops_the_run()
        {
            var props = StrategyStep4Tests.Props(pyramiding: 2, rules: FillRules.TradingView, capital: 100);
            var limited = Run(props, ZeroBars(), ZeroScript(), limit: null, drawdown: Drawdown(500, RiskLimitUnit.PercentOfEquity));
            var b = limited.Trades.Single(t => t.EntryId == "B");
            Assert.Equal(T0.AddHours(24), b.ExitTime);                       // the close of bar 4
            Assert.Equal("Close Position (Equity at or below zero)", b.ExitReason);
            Assert.DoesNotContain(limited.Trades, t => t.EntryId == "Later");

            var free = Run(props, ZeroBars(), ZeroScript());
            Assert.NotEqual("Close Position (Equity at or below zero)", free.Trades.Single(t => t.EntryId == "B").ExitReason);
        }

        [Fact]
        public void Zero_equity_says_so_in_plain_words_under_the_terminal_rules()
        {
            var props = StrategyStep4Tests.Props(pyramiding: 2, rules: FillRules.Terminal, capital: 100);
            var limited = Run(props, ZeroBars(), ZeroScript(), drawdown: Drawdown(500, RiskLimitUnit.PercentOfEquity));
            Assert.Equal("Closed: equity is at or below zero", limited.Trades.Single(t => t.EntryId == "B").ExitReason);
        }

        private static List<Ohlcv> ZeroBars()
        {
            var bars = Flat(12);
            Set(bars, 3, 320, 321, 319, 320);
            Set(bars, 4, 320, 321, 319, 320);
            return bars;
        }

        private static EntryOrder Half(string id) => new(id, OrderSide.Sell, 0.5, null, null);

        private static Action<int, IStrategyContext> ZeroScript() => (i, c) =>
        {
            if (i == 0) c.Entry(Half("A"));
            if (i == 1) c.Entry(Half("B"));
            if (i == 2) c.Close(new CloseOrder("closeA", 1.0, null, "A"));
            if (i == 5) c.Entry(Half("Later"));
        };

        // ── Pine ─────────────────────────────────────────────────────────────

        [Fact]
        public void Pine_registers_the_two_functions_and_takes_the_symbol_zone_for_the_day()
        {
            var created = PineStrategy.Create("""
                //@version=5
                strategy("R")
                strategy.risk.max_intraday_loss(5, strategy.cash)
                strategy.risk.max_drawdown(10, strategy.percent_of_equity, "stop")
                """, new PineRuntimeOptions { MinTick = 0.01, TimeZone = "America/New_York" });
            Assert.True(created.Strategy is not null, string.Join(" | ", created.Problems));
            Assert.Equal("America/New_York", created.Strategy!.DayZone.Id);
        }

        [Fact]
        public void Pine_passes_the_limit_to_the_broker()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var created = PineStrategy.Create("""
                //@version=5
                strategy("R")
                strategy.risk.max_intraday_loss(5, strategy.cash)
                if bar_index == 0
                    strategy.entry("L", strategy.long)
                """, new PineRuntimeOptions { MinTick = 0.01 }, FillRules.TradingView);
            Assert.True(created.Strategy is not null, string.Join(" | ", created.Problems));
            var props = created.Strategy!.Properties;
            var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), FillModels.For(props), bars);
            var runner = new StrategyRunner(created.Strategy, broker, new RunnerOptions());
            for (int i = 0; i < bars.Count - 1; i++)
                runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
            runner.Finish(bars[^1]);
            Assert.Equal(DayLabel, runner.Result(props).Trades[0].ExitReason);
        }

        // The backtester builds its broker without a day zone. The script's symbol zone still sets the day:
        // in Dhaka (UTC+6, no summer time) bar 3 is the next day, so the buy given there fills.
        [Fact]
        public void A_pine_limit_carries_the_symbol_zone_to_a_broker_built_without_one()
        {
            var bars = Flat(8);
            Set(bars, 2, 100, 101, 93, 95);
            var created = PineStrategy.Create("""
                //@version=5
                strategy("R")
                strategy.risk.max_intraday_loss(5, strategy.cash)
                if bar_index == 0
                    strategy.entry("L", strategy.long)
                if bar_index == 3
                    strategy.entry("Next", strategy.long)
                """, new PineRuntimeOptions { MinTick = 0.01, TimeZone = "Asia/Dhaka" }, FillRules.TradingView);
            Assert.True(created.Strategy is not null, string.Join(" | ", created.Problems));
            var props = created.Strategy!.Properties;
            var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), FillModels.For(props), bars);
            var runner = new StrategyRunner(created.Strategy, broker, new RunnerOptions());
            for (int i = 0; i < bars.Count - 1; i++)
                runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
            runner.Finish(bars[^1]);
            var trades = runner.Result(props).Trades;
            Assert.Equal(DayLabel, trades[0].ExitReason);
            Assert.Contains(trades, t => t.EntryId == "Next");
        }

        [Theory]
        [InlineData("strategy.risk.max_cons_loss_days(3, \"\")", "strategy.risk.max_cons_loss_days")]
        [InlineData("strategy.risk.allow_entry_in(strategy.direction.long)", "strategy.risk.allow_entry_in")]
        [InlineData("strategy.risk.max_position_size(5)", "strategy.risk.max_position_size")]
        [InlineData("strategy.risk.max_intraday_filled_orders(5, \"\")", "strategy.risk.max_intraday_filled_orders")]
        public void The_other_risk_calls_are_still_refused_by_name(string line, string name)
        {
            var created = PineStrategy.Create("//@version=5\nstrategy(\"T\")\n" + line + "\n",
                new PineRuntimeOptions { MinTick = 0.01 });
            Assert.Null(created.Strategy);
            Assert.Contains(created.Problems, p => p.Contains(name) && p.Contains("not available yet"));
        }
    }
}
