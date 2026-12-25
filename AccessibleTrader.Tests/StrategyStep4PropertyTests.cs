using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Random bars and random order streams from fixed seeds, run under both rule sets with zero costs.
    /// Whatever the orders, the books must hold: every fill inside its bar's range (a gap fills at the
    /// open, which is inside it), no negative or zero quantity, the open position equal to the sum of
    /// the fills, and no two orders of one cancel group both filled.
    /// </summary>
    public class StrategyStep4PropertyTests
    {
        public static IEnumerable<object[]> Cases()
        {
            foreach (int seed in new[] { 12345, 777, 20261224 })
                foreach (var rules in new[] { FillRules.Terminal, FillRules.TradingView })
                    foreach (int pyramiding in new[] { 1, 2, 3 })
                        yield return new object[] { seed, rules, pyramiding };
        }

        private static List<Ohlcv> RandomBars(Random rng, int n)
        {
            var bars = new List<Ohlcv>();
            double close = 100;
            for (int i = 0; i < n; i++)
            {
                double open = close * (1 + (rng.NextDouble() - 0.5) * 0.04);   // gaps of up to 2 percent
                double hi = Math.Max(open, open * (1 + rng.NextDouble() * 0.03));
                double lo = Math.Min(open, open * (1 - rng.NextDouble() * 0.03));
                close = lo + (hi - lo) * rng.NextDouble();
                bars.Add(new Ohlcv(T0.AddHours(i), open, hi, lo, close, 10));
            }
            return bars;
        }

        private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        [Theory]
        [MemberData(nameof(Cases))]
        public void The_books_hold_over_random_bars_and_orders(int seed, FillRules rules, int pyramiding)
        {
            var rng = new Random(seed);
            var bars = RandomBars(rng, 300);
            var byTime = bars.ToDictionary(b => b.Date);
            var groupOf = new Dictionary<string, string>();       // entry id -> its cancel group
            var restingIds = new HashSet<string>();               // entries with a limit or a stop
            int serial = 0;
            double running = 0;
            var seen = 0;
            var violations = new List<string>();
            var props = Props(pyramiding: pyramiding, rules: rules, size: 1.0);
            Scripted? holder = null;

            var o = Go(props, bars, (i, c) =>
            {
                // Check the book against the fills so far.
                var fills = holder!.Fills;
                for (; seen < fills.Count; seen++)
                    running += (fills[seen].Side == OrderSide.Buy ? 1 : -1) * fills[seen].Quantity;
                double open = c.OpenTrades.Sum(t => (t.Side == OrderSide.Buy ? 1 : -1) * t.Quantity);
                if (Math.Abs(open - running) > 1e-6)
                    violations.Add($"bar {i}: open {open} but fills sum to {running}");

                var b = bars[i];
                double px = b.Close;
                int orders = rng.Next(0, 4);
                string? group = rng.Next(3) == 0 ? $"g{i}" : null;
                for (int k = 0; k < orders; k++)
                {
                    var side = rng.Next(2) == 0 ? OrderSide.Buy : OrderSide.Sell;
                    double qty = 1 + rng.Next(3);
                    string id = $"E{++serial}";
                    double? limit = null, stop = null;
                    switch (rng.Next(5))
                    {
                        case 1: limit = px * (1 + (rng.NextDouble() - 0.5) * 0.04); break;
                        case 2: stop = px * (1 + (rng.NextDouble() - 0.5) * 0.04); break;
                        case 3:
                            stop = px * (1 + (rng.NextDouble() - 0.5) * 0.04);
                            limit = stop + (side == OrderSide.Buy ? 1 : -1) * px * rng.NextDouble() * 0.01;
                            break;
                    }
                    if (group != null) groupOf[id] = group;
                    if (limit != null || stop != null) restingIds.Add(id);
                    c.Entry(new EntryOrder(id, side, qty, limit, stop, group));
                    if (rng.Next(2) == 0)
                        c.Exit(new ExitOrder($"x{serial}", id,
                            rng.Next(2) == 0 ? px * (side == OrderSide.Buy ? 1.02 : 0.98) : null,
                            rng.Next(2) == 0 ? px * (side == OrderSide.Buy ? 0.98 : 1.02) : null, null,
                            Portion: rng.Next(2) == 0 ? 1.0 : 0.5));
                }
                if (rng.Next(25) == 0) c.CloseAll("random");
                if (rng.Next(20) == 0 && serial > 0) c.Cancel(new CancelOrder($"E{rng.Next(1, serial + 1)}"));
            }, out holder);

            foreach (var f in o.Fills)
            {
                var b = byTime[f.Time];
                if (f.Price < b.Low - 1e-9 || f.Price > b.High + 1e-9)
                    violations.Add($"{f.OrderId} filled at {f.Price} outside [{b.Low}, {b.High}]");
                if (!(f.Quantity > 0)) violations.Add($"{f.OrderId} has quantity {f.Quantity}");
            }
            foreach (var t in o.Trades)
                if (!(t.Quantity > 0)) violations.Add($"trade {t.EntryId} has quantity {t.Quantity}");

            double sum = o.Fills.Sum(f => (f.Side == OrderSide.Buy ? 1 : -1) * f.Quantity);
            if (Math.Abs(sum) > 1e-6) violations.Add($"the fills end at {sum}, not flat");

            foreach (var g in o.Entries.Where(f => groupOf.ContainsKey(f.OrderId)).GroupBy(f => groupOf[f.OrderId]))
            {
                // TradingView lets market orders of one cancel group fill together on the bar they
                // were given for; anything that rested is cancelled by the first fill.
                var first = g.OrderBy(f => f.Time).First();
                int allowed = rules == FillRules.TradingView
                    ? g.Count(f => f == first || (!restingIds.Contains(f.OrderId) && f.Time == first.Time && !restingIds.Contains(first.OrderId)))
                    : 1;
                if (g.Count() > allowed) violations.Add($"group {g.Key} filled {g.Count()} entries");
            }

            Assert.True(o.Fills.Count > 20, "the stream must trade, or the checks prove nothing");
            Assert.Empty(violations);
        }
    }
}
