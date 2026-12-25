using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Services.Strategies
{
    /// <summary>
    /// Default <see cref="IRiskPlanResolver"/>. Implements the side-symmetric stop/target math
    /// for the price-only stop sources (PercentOfPrice, AtrMultiple, BelowSwingLow, Fixed) and
    /// the price-only target sources (RiskRewardMultiple, PercentOfPrice, Fixed). Phase-4
    /// sources (BelowSupport, BelowKijun, BelowKumo, NextResistance) are implemented in
    /// Session C against <see cref="ILevelService"/> — the resolver consults the registered
    /// level providers (drawn horizontals, swing pivots, Cipher SR pivots, Ichimoku Kijun/Kumo)
    /// to compute the stop/target price. <c>BelowLvn</c> / <c>NextHvn</c> / <c>NextHvn</c> /
    /// <c>Poc</c> / <c>Vah</c> / <c>FibExtension</c> still return null pending VPVR/TPO
    /// integration in a follow-up session.
    /// </summary>
    public class RiskPlanResolver : IRiskPlanResolver
    {
        private readonly ILevelService? _levels;

        /// <summary>
        /// What each target really closes: each portion held to 0..1, and a ladder that adds up
        /// to more than the whole position scaled down so it adds up to exactly the whole (the
        /// shape kept). A ladder under 100 percent is left alone: the rest rides to the stop or
        /// trail. The run, the outline's sentences and the exported summary all use this one
        /// rule, so what is said is what is done.
        /// </summary>
        public static IReadOnlyList<double> ClosedShares(IEnumerable<double> portions)
        {
            var shares = portions.Select(p => Math.Clamp(p, 0.0, 1.0)).ToList();
            double sum = shares.Sum();
            if (sum > 1.0)
                for (int i = 0; i < shares.Count; i++) shares[i] /= sum;
            return shares;
        }

        public RiskPlanResolver(ILevelService? levels = null)
        {
            _levels = levels;
        }

        public ResolvedRiskPlan? Resolve(
            RiskPlan plan,
            OrderSide side,
            IReadOnlyList<Ohlcv> history,
            WorkspaceState state,
            double? accountEquity = null)
            => Resolve(plan, side, history, state, accountEquity, out _);

        public ResolvedRiskPlan? Resolve(
            RiskPlan plan,
            OrderSide side,
            IReadOnlyList<Ohlcv> history,
            WorkspaceState state,
            double? accountEquity,
            out string? whyNot)
            => ResolveCore(plan, side, history, state, accountEquity, hasStop: true, hasTargets: true, out whyNot);

        /// <summary>
        /// The outline's reading (docs/STRATEGY_DESIGN.md 14.10 item 16): an entry may have no stop or
        /// no targets, because it can leave some other way (a trail, an exit on a condition, after N
        /// bars). Nothing is invented. Without a stop, <see cref="ResolvedRiskPlan.StopPrice"/> is NaN,
        /// a target in risk multiples cannot be worked out, a size by risk comes to zero, and the
        /// minimum reward to risk gate does not apply. Without targets the list is empty and the gate
        /// does not apply. With both, this is exactly <see cref="Resolve(RiskPlan, OrderSide, IReadOnlyList{Ohlcv}, WorkspaceState, double?, out string?)"/>.
        /// </summary>
        public ResolvedRiskPlan? ResolveOpen(
            RiskPlan plan, OrderSide side, IReadOnlyList<Ohlcv> history, WorkspaceState state,
            double? accountEquity, bool hasStop, bool hasTargets, out string? whyNot)
            => ResolveCore(plan, side, history, state, accountEquity, hasStop, hasTargets, out whyNot);

        private ResolvedRiskPlan? ResolveCore(
            RiskPlan plan,
            OrderSide side,
            IReadOnlyList<Ohlcv> history,
            WorkspaceState state,
            double? accountEquity,
            bool hasStop,
            bool hasTargets,
            out string? whyNot)
        {
            whyNot = null;
            if (plan == null || history.Count == 0) return null;

            // Entry: only Immediate is honored at resolver level. Non-Immediate triggers go
            // through the entry-armed state machine in ConfigurableStrategy — see Session B.
            double entry = history[^1].Close;

            // Resolve the stop. Returns NaN if the plan references an unimplemented source.
            double stop = double.NaN;
            double riskPerUnit = double.NaN;
            if (hasStop)
            {
                stop = ResolveStop(plan.Stop, side, entry, history, state);
                if (double.IsNaN(stop))
                {
                    if (LevelFailure() is string failed) whyNot = $"no stop: {failed} failed";
                    return null;
                }

                // Stop must be on the loss side of entry — invalid plans (stop above entry on a long)
                // are rejected here so callers don't have to defensive-check downstream.
                riskPerUnit = side == OrderSide.Buy ? entry - stop : stop - entry;
                if (riskPerUnit <= 0.0) return null;
            }

            // Resolve the TP ladder. Each rung is independent — early rungs may be valid even
            // if a later rung references an unimplemented source. Drop unresolved rungs.
            var tpPrices = new List<double>();
            var portions = new List<double>();
            string? targetFailure = null;
            foreach (var rung in hasTargets ? plan.TpLadder : Array.Empty<TpLadderRung>())
            {
                double tp = ResolveTarget(rung, side, entry, riskPerUnit, history, state);
                if (double.IsNaN(tp)) { targetFailure ??= LevelFailure(); continue; }
                tpPrices.Add(tp);
                portions.Add(Math.Clamp(rung.ClosePortion, 0.0, 1.0));
            }
            if (tpPrices.Count == 0 && hasTargets)
            {
                if (targetFailure != null) whyNot = $"no target: {targetFailure} failed";
                return null;
            }

            // Normalise over-allocated ladders. Per-rung clamping can't catch portions
            // that individually sit in [0,1] but SUM past 1.0 ([0.5, 0.5, 0.5] = 150% of
            // the position) — downstream the backtester's Math.Min(remaining, …) silently
            // shrank the later rungs, so the user's configured ladder wasn't what actually
            // executed. Scale every rung proportionally so the shape of the ladder is
            // preserved and the total never exceeds the position. Sums UNDER 1.0 are
            // intentional ("let the remainder ride") and left untouched.
            portions = ClosedShares(portions).ToList();

            // First-target reward/risk ratio is the gate.
            // Without a stop or without a target there is no first-target ratio, so no gate.
            double rr = double.NaN;
            if (hasStop && tpPrices.Count > 0)
            {
                double firstTpReward = side == OrderSide.Buy ? tpPrices[0] - entry : entry - tpPrices[0];
                rr = firstTpReward / riskPerUnit;
                if (rr < plan.MinRewardRiskRatio) return null;
            }

            // LIVE equity when the caller knows it, the plan's static notional otherwise.
            //
            // A non-positive figure means the host has an equity source but no balance has
            // been reported yet — NOT an empty account. Refusing to size there would stop
            // every strategy on a fresh session, silently, which in this app is a worse
            // failure than sizing against the notional for one bar. The caller is expected to
            // pass null rather than 0 for "unknown"; this is the belt-and-braces reading.
            double sizingEquity = accountEquity is > 0 ? accountEquity.Value : plan.NotionalEquity;

            double qty = ResolveQuantity(plan.Sizing, sizingEquity, hasStop ? riskPerUnit : 0.0);
            double riskCash = hasStop ? qty * riskPerUnit : 0.0;

            string notes = hasStop ? BuildNotes(plan.Stop, side, stop, history) : "";

            return new ResolvedRiskPlan(
                EntryPrice: entry,
                StopPrice: stop,
                TpPrices: tpPrices,
                ClosePortions: portions,
                Quantity: qty,
                RewardRiskRatio: rr,
                RiskCash: riskCash,
                Notes: notes);
        }

        /// <summary>The level sources that failed in the query just made, or null.</summary>
        private string? LevelFailure() => _levels?.LastFailure;

        // ── Stop placement ────────────────────────────────────────────────────

        private double ResolveStop(StopSource s, OrderSide side, double entry,
            IReadOnlyList<Ohlcv> history, WorkspaceState state)
        {
            int sign = side == OrderSide.Buy ? -1 : +1; // longs = stop below, shorts = stop above

            switch (s.Kind)
            {
                case StopSourceKind.PercentOfPrice:
                {
                    double dist = entry * (s.PercentValue / 100.0);
                    return entry + sign * dist - sign * s.BufferTicks;
                }
                case StopSourceKind.AtrMultiple:
                {
                    double atr = ComputeAtr(history, s.AtrPeriod);
                    if (double.IsNaN(atr) || atr <= 0) return double.NaN;
                    double dist = atr * s.AtrMultiple;
                    return entry + sign * dist - sign * s.BufferTicks;
                }
                case StopSourceKind.BelowSwingLow:
                {
                    int n = Math.Min(s.LookbackBars, history.Count);
                    if (n <= 0) return double.NaN;
                    double extreme = side == OrderSide.Buy ? double.PositiveInfinity : double.NegativeInfinity;
                    for (int i = history.Count - n; i < history.Count; i++)
                    {
                        if (side == OrderSide.Buy)
                            extreme = Math.Min(extreme, history[i].Low);
                        else
                            extreme = Math.Max(extreme, history[i].High);
                    }
                    if (double.IsInfinity(extreme)) return double.NaN;
                    return extreme + sign * s.BufferTicks;
                }
                case StopSourceKind.Fixed:
                    return s.FixedPrice;

                // ── Phase-4 sources implemented Session C via ILevelService ──
                case StopSourceKind.BelowSupport:
                {
                    if (_levels == null) return double.NaN;
                    // For longs we want the nearest level *below* entry that could act as support;
                    // for shorts we want the nearest level *above* entry that could act as resistance.
                    var lvl = side == OrderSide.Buy
                        ? _levels.NearestBelow(entry, history, state)
                        : _levels.NearestAbove(entry, history, state);
                    if (lvl == null) return double.NaN;
                    return lvl.Price + sign * s.BufferTicks;
                }
                case StopSourceKind.BelowKijun:
                {
                    if (_levels == null) return double.NaN;
                    var lvl = FirstLevelOfKind(history, state, LevelKind.Kijun);
                    if (lvl == null) return double.NaN;
                    return lvl.Price + sign * s.BufferTicks;
                }
                case StopSourceKind.BelowKumo:
                {
                    if (_levels == null) return double.NaN;
                    // Long: stop below the cloud's lower edge. Short: stop above the cloud's upper edge.
                    var lvl = side == OrderSide.Buy
                        ? FirstLevelOfKind(history, state, LevelKind.KumoBottom)
                        : FirstLevelOfKind(history, state, LevelKind.KumoTop);
                    if (lvl == null) return double.NaN;
                    return lvl.Price + sign * s.BufferTicks;
                }

                case StopSourceKind.BelowLvn:
                {
                    if (_levels == null) return double.NaN;
                    // Long: place stop just below the nearest LVN below entry — LVNs are
                    // breakout-acceleration zones, so a stop below one is rarely re-tested.
                    // Short: mirror with the nearest LVN above entry.
                    var lvl = side == OrderSide.Buy
                        ? _levels.NearestBelow(entry, history, state, LevelKind.Lvn)
                        : _levels.NearestAbove(entry, history, state, LevelKind.Lvn);
                    if (lvl == null) return double.NaN;
                    return lvl.Price + sign * s.BufferTicks;
                }

                case StopSourceKind.BelowComponent:
                {
                    // Read the latest value of the referenced indicator component from
                    // the workspace's active series list. Longs: stop below the value;
                    // shorts: mirror above. If the component is missing or NaN we return
                    // NaN so the resolver rejects the plan with a clear reason.
                    double compVal = ReadLatestComponent(state, s.IndicatorCode, s.ComponentName, history.Count);
                    if (double.IsNaN(compVal)) return double.NaN;

                    // For a long, the stop must be BELOW the component (subtract buffer).
                    // For a short, ABOVE (add buffer). sign is -1 for longs, +1 for shorts.
                    return compVal + sign * Math.Abs(s.BufferTicks);
                }

                default:
                    return double.NaN;
            }
        }

        // ── Target placement ─────────────────────────────────────────────────

        private double ResolveTarget(TpLadderRung r, OrderSide side, double entry, double riskPerUnit,
            IReadOnlyList<Ohlcv> history, WorkspaceState state)
        {
            int sign = side == OrderSide.Buy ? +1 : -1;
            switch (r.Kind)
            {
                case TargetSourceKind.RiskRewardMultiple:
                    return entry + sign * (riskPerUnit * r.Multiple);
                case TargetSourceKind.PercentOfPrice:
                    return entry + sign * (entry * (r.PercentValue / 100.0));
                case TargetSourceKind.Fixed:
                    return r.FixedPrice;

                case TargetSourceKind.NextResistance:
                {
                    if (_levels == null) return double.NaN;
                    // Long: nearest level above entry. Short: nearest level below entry.
                    var lvl = side == OrderSide.Buy
                        ? _levels.NearestAbove(entry, history, state)
                        : _levels.NearestBelow(entry, history, state);
                    return lvl?.Price ?? double.NaN;
                }

                case TargetSourceKind.NextHvn:
                {
                    if (_levels == null) return double.NaN;
                    var lvl = side == OrderSide.Buy
                        ? _levels.NearestAbove(entry, history, state, LevelKind.Hvn)
                        : _levels.NearestBelow(entry, history, state, LevelKind.Hvn);
                    return lvl?.Price ?? double.NaN;
                }
                case TargetSourceKind.Poc:
                {
                    if (_levels == null) return double.NaN;
                    // POC is direction-neutral — for longs we want a POC above entry, for shorts
                    // a POC below. Falls back to the *nearest* POC of either direction so
                    // mean-reversion strategies can target a POC even when several profiles overlap.
                    var lvl = side == OrderSide.Buy
                        ? _levels.NearestAbove(entry, history, state, LevelKind.Poc)
                        : _levels.NearestBelow(entry, history, state, LevelKind.Poc);
                    return lvl?.Price ?? double.NaN;
                }
                case TargetSourceKind.Vah:
                {
                    if (_levels == null) return double.NaN;
                    // Long → VAH above. Short → VAL below (reuses VAL kind, since "Vah" enum
                    // value semantically means "value-area boundary in the trade direction").
                    var kind = side == OrderSide.Buy ? LevelKind.Vah : LevelKind.Val;
                    var lvl = side == OrderSide.Buy
                        ? _levels.NearestAbove(entry, history, state, kind)
                        : _levels.NearestBelow(entry, history, state, kind);
                    return lvl?.Price ?? double.NaN;
                }
                case TargetSourceKind.FibExtension:
                {
                    // Compute the most recent measured swing (high-to-low or low-to-high) over
                    // the last ~50 bars and project the configured Fib level (default 1.618).
                    // Independent of ILevelService — pure history-derived math.
                    return ComputeFibExtension(history, side, r.FibLevel);
                }

                case TargetSourceKind.AtComponent:
                {
                    // Target lives at the referenced indicator component's latest value.
                    // Example: "exit long when price reaches EMA 50". The target is only valid
                    // if it's on the profit side of entry — a TP at EMA 50 below a long entry
                    // is nonsensical and gets rejected here.
                    double compVal = ReadLatestComponent(state, r.IndicatorCode, r.ComponentName, history.Count);
                    if (double.IsNaN(compVal)) return double.NaN;

                    if (side == OrderSide.Buy && compVal <= entry)  return double.NaN;
                    if (side == OrderSide.Sell && compVal >= entry) return double.NaN;
                    return compVal;
                }

                default:
                    return double.NaN;
            }
        }

        /// <summary>
        /// Looks up the value of an indicator component AT THE CURRENT BAR from the workspace's
        /// active series list. Returns NaN if the series/component doesn't exist or its data
        /// buffer has nothing at or before the current bar. Used by BelowComponent /
        /// AtComponent stop and target sources.
        ///
        /// <para>
        /// <paramref name="barCount"/> is the strategy's history length, and clipping to it is
        /// the whole point of the parameter. This method used to read <c>arr[arr.Length - 1]</c>
        /// — the last bar of the CHART. In a backtest that placed every stop and every target
        /// from a value the market had not printed yet: "stop below EMA 50" on two years of
        /// history sized a trade in month three against today's EMA 50. It is not a reporting
        /// error either — <c>riskPerUnit</c> gates the reward:risk check and drives position
        /// size, so one wrong read corrupts the entry filter, the stated R:R and the quantity
        /// together. Live, <paramref name="barCount"/> equals the array length and the clip
        /// does nothing.
        /// </para>
        /// </summary>
        private static double ReadLatestComponent(WorkspaceState state, string indicatorCode, string componentName, int barCount)
        {
            if (string.IsNullOrWhiteSpace(indicatorCode) || string.IsNullOrWhiteSpace(componentName))
                return double.NaN;

            foreach (var series in state.ActiveSeries)
            {
                if (!string.Equals(series.IndicatorCode, indicatorCode, StringComparison.OrdinalIgnoreCase))
                    continue;

                var arr = series.GetComponentData(componentName);
                if (arr == null || arr.Length == 0) return double.NaN;

                // The current bar, never past it.
                int cur = Math.Min(barCount, arr.Length) - 1;
                if (cur < 0) return double.NaN;

                // Walk backward past any trailing NaN bars so live-updating pre-warm
                // gaps don't break the read. Bounded scan (last 10 bars) for safety —
                // bounded relative to the current bar, not to the end of the array.
                int scanLimit = Math.Max(0, cur - 9);
                for (int i = cur; i >= scanLimit; i--)
                {
                    if (!double.IsNaN(arr[i])) return arr[i];
                }
                return double.NaN;
            }

            return double.NaN;
        }

        // ── Sizing ────────────────────────────────────────────────────────────

        private static double ResolveQuantity(PositionSizing sizing, double equity, double riskPerUnit)
        {
            switch (sizing.Mode)
            {
                case SizingMode.FixedRiskPercent:
                {
                    if (riskPerUnit <= 0) return 0.0;
                    return Math.Max(0.0, equity * sizing.RiskPercent / riskPerUnit);
                }
                case SizingMode.FixedRiskCash:
                {
                    if (riskPerUnit <= 0) return 0.0;
                    return Math.Max(0.0, sizing.RiskCash / riskPerUnit);
                }
                case SizingMode.FixedQuantity:
                default:
                    return Math.Max(0.0, sizing.FixedQuantity);
            }
        }

        // ── Fib extension helper ──────────────────────────────────────────────

        /// <summary>
        /// Projects a Fibonacci extension target from the most recent significant swing.
        /// For longs: finds the lowest low and the highest high in the last ~50 bars where
        /// the high comes after the low (impulse leg up), then targets entry + (highHigh - lowLow) × FibLevel.
        /// Mirror for shorts. Returns NaN when no valid swing exists.
        /// </summary>
        private static double ComputeFibExtension(IReadOnlyList<Ohlcv> history, OrderSide side, double fibLevel)
        {
            const int lookback = 50;
            if (history.Count < 5) return double.NaN;
            int from = System.Math.Max(0, history.Count - lookback);

            int lowIdx = from, highIdx = from;
            double lowVal = history[from].Low, highVal = history[from].High;
            for (int i = from + 1; i < history.Count; i++)
            {
                if (history[i].Low  < lowVal)  { lowVal  = history[i].Low;  lowIdx  = i; }
                if (history[i].High > highVal) { highVal = history[i].High; highIdx = i; }
            }

            if (side == OrderSide.Buy)
            {
                // Need an upward swing — high must come after low.
                if (highIdx <= lowIdx) return double.NaN;
                double range = highVal - lowVal;
                if (range <= 0) return double.NaN;
                return lowVal + range * fibLevel;
            }
            else
            {
                // Need a downward swing — low must come after high.
                if (lowIdx <= highIdx) return double.NaN;
                double range = highVal - lowVal;
                if (range <= 0) return double.NaN;
                return highVal - range * fibLevel;
            }
        }

        // ── ATR helper ────────────────────────────────────────────────────────

        /// <summary>
        /// Wilder's ATR on the newest bar, the smoothing the chart's ATR pane uses. Until
        /// 2026-11-20 this was a plain mean of the last <paramref name="period"/> true ranges,
        /// so a stop sized here and the ATR the chart read out were two different numbers for
        /// one trade (code review).
        /// </summary>
        internal static double ComputeAtr(IReadOnlyList<Ohlcv> history, int period)
        {
            if (period <= 0 || history.Count < period + 1) return double.NaN;
            var bars = history as Ohlcv[] ?? history.ToArray();
            return AccessibleTrader.Sdk.Indicators.IndicatorMath.Atr(bars, period)[^1];
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private PriceLevel? FirstLevelOfKind(IReadOnlyList<Ohlcv> history, WorkspaceState state, LevelKind kind)
        {
            if (_levels == null) return null;
            foreach (var lvl in _levels.GetAllLevels(history, state))
                if (lvl.Kind == kind) return lvl;
            return null;
        }

        private static string BuildNotes(StopSource s, OrderSide side, double stop, IReadOnlyList<Ohlcv> history)
        {
            string sideWord = side == OrderSide.Buy ? "below" : "above";
            string stopStr = SpeechPriceFormatter.FormatPrice(stop);
            return s.Kind switch
            {
                StopSourceKind.PercentOfPrice => $"Stop {sideWord} entry by {s.PercentValue:F2}%",
                StopSourceKind.AtrMultiple    => $"Stop {sideWord} entry at {s.AtrMultiple:F1} × ATR({s.AtrPeriod})",
                StopSourceKind.BelowSwingLow  => $"Stop {sideWord} {s.LookbackBars}-bar swing extreme at {stopStr}",
                StopSourceKind.Fixed          => $"Stop fixed at {stopStr}",
                StopSourceKind.BelowSupport   => $"Stop {sideWord} nearest S/R level at {stopStr}",
                StopSourceKind.BelowKijun     => $"Stop {sideWord} Ichimoku Kijun at {stopStr}",
                StopSourceKind.BelowKumo      => $"Stop {sideWord} Ichimoku Kumo at {stopStr}",
                StopSourceKind.BelowLvn       => $"Stop {sideWord} nearest volume profile LVN at {stopStr}",
                StopSourceKind.BelowComponent => $"Stop {sideWord} {s.IndicatorCode} {s.ComponentName} at {stopStr}",
                _                             => $"Stop at {stopStr}"
            };
        }
    }
}
