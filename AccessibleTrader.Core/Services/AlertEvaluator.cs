using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Core.Services.Strategies;

namespace AccessibleTrader.Core.Services
{
    public class AlertEvaluator : IAlertEvaluator
    {
        private readonly ISdkCandlePatternAnalyzer _patternAnalyzer;
        private readonly IIndicatorContextAnalyzer _contextAnalyzer;
        private readonly ILevelService? _levels;
        // Tracks the trend direction seen on the previous bar per alert+series pair,
        // so EvaluateTrendChange detects actual direction flips rather than any non-flat trend.
        //
        // CONCURRENT, like _treeState below and for the same reason — which _treeState's own
        // comment spelled out while its two siblings stayed plain Dictionary. IAlertEvaluator
        // is a singleton on desktop and BackgroundMonitoringService hands that SAME INSTANCE
        // to every BackgroundWorkspaceMonitor, each running its own Task.Run loop. Three
        // monitored tabs firing near-simultaneously write concurrently, and a plain Dictionary
        // resize race ends in a corrupted bucket chain or an infinite loop that hangs the
        // monitor thread permanently — which presents to the user as "my alerts stopped",
        // with nothing said and nothing logged.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TrendDirection> _previousTrends =
            new(StringComparer.OrdinalIgnoreCase);

        // Part D: strategy condition evaluator for advanced (tree) alerts.
        // Optional so minimal test constructions keep working; when null, tree alerts
        // simply never fire. (An earlier version of this comment said the null case
        // "logs once via the try/catch above" — it does not: TryEvaluateTree returns
        // null without throwing, so nothing was logged and nothing was announced.)
        private readonly Strategies.IConditionEvaluator? _conditionEvaluator;

        // Tree alerts whose degradation has already been reported once, so a leaf that
        // cannot be evaluated is announced on the bar it first goes quiet rather than on
        // every tick for the rest of the session.
        // Concurrent for the same reason as _previousTrends and _lastSimpleFire. A HashSet
        // has no thread-safe form, so this is a ConcurrentDictionary used as a set — Add
        // becomes TryAdd, which keeps the "report once" semantics the call site relies on
        // (it uses the return value to decide whether to speak).
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte>
            _reportedDegradations = new(StringComparer.OrdinalIgnoreCase);

        // Edge-trigger memory per tree alert: was the tree true on the last
        // evaluation, and when did it last fire? Concurrent because the focused
        // pipeline and a background monitor can hand an alert off between them
        // (only one drives it at a time, but the handoff can overlap a tick).
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (bool WasTrue, DateTime LastFiredUtc)>
            _treeState = new(StringComparer.OrdinalIgnoreCase);

        public AlertEvaluator(
            ISdkCandlePatternAnalyzer patternAnalyzer,
            IIndicatorContextAnalyzer contextAnalyzer,
            ILevelService? levels = null,
            Strategies.IConditionEvaluator? conditionEvaluator = null)
        {
            _patternAnalyzer = patternAnalyzer;
            _contextAnalyzer = contextAnalyzer;
            _levels          = levels;
            _conditionEvaluator = conditionEvaluator;
        }

        /// <summary>
        /// Whether a price or candle crossing counts the newest bar's high and low, not only its
        /// close. Off on the chart, where every tick is evaluated and the close IS the price. On
        /// for the hosted monitor, which looks once a minute and hands in a bar spanning every
        /// price since its last look (<c>AwayPriceWindow</c>): a run through the level and back
        /// between two looks is still a crossing, and it is the one a person away from the
        /// screen most needs told about. Fixed levels only; a line's value is per bar.
        /// </summary>
        public bool CrossingsReadTheRange { get; set; }

        /// <summary>Raised when an alert rule throws during evaluation — the
        /// consumer decides how loudly to surface it (the orchestrator speaks the
        /// first failure per alert and journals it).</summary>
        public event Action<AlertDefinition, Exception>? EvaluationFailed;

        /// <summary>Raised the first time a tree alert evaluates false because a leaf could
        /// not be answered — an HTF leaf with no pre-warmed data, or a component the
        /// causality contract refuses — rather than because the market did not meet it.
        /// Those two outcomes are identical silence otherwise, which is the worst shape a
        /// failure can take in this product: the user believes the alert is watching.
        /// Once per alert id; re-armed when the alert is edited (Add/Remove clears it).</summary>
        public event Action<AlertDefinition, string>? EvaluationDegraded;

        /// <summary>Lets the orchestrator re-arm the once-per-alert gates when an alert is
        /// edited, so a fixed alert can report a NEW problem instead of staying quiet
        /// because its old one was already announced.</summary>
        public void ResetDegradationGate(string alertId) => _reportedDegradations.TryRemove(alertId, out _);

        public IEnumerable<AlertFired> EvaluateAlerts(
            IReadOnlyList<AlertDefinition> alerts,
            WorkspaceState state,
            Ohlcv newBar,
            Ohlcv previousBar,
            IReadOnlyDictionary<string, double> previousValues)
        {
            var results = new List<AlertFired>();
            // The market's own two bars, whatever the chart draws: what "price touches" reads.
            var market = state.ChartStyle.IsBrickStyle() ? OnTheMarket(state, newBar, previousBar) : (newBar, previousBar);
            (newBar, previousBar) = OnTheMarket(state, newBar, previousBar);

            foreach (var alert in alerts)
            {
                if (!alert.IsActive) continue;

                try
                {
                    var fired = TryEvaluate(alert, state, newBar, previousBar, previousValues, market);
                    if (fired != null) results.Add(fired);
                }
                catch (Exception ex)
                {
                    // A broken alert rule (missing indicator component, divide-by-zero
                    // on a new data shape) must not silently stop firing forever with
                    // no way for the user to find out. The orchestrator subscribes to
                    // this and announces the FIRST failure per alert (then stays quiet
                    // — one broken rule must not spam every bar).
                    System.Diagnostics.Debug.WriteLine(
                        $"[AlertEvaluator] Alert '{alert.Id}' evaluation failed: {ex.GetType().Name}: {ex.Message}");
                    EvaluationFailed?.Invoke(alert, ex);
                }
            }

            return results;
        }

        /// <summary>
        /// The two bars price, candle and point-of-control alerts read. On a chart built off the
        /// clock (Renko, range bars, line break) they are the REAL time bars behind it: a brick's
        /// close is a box edge, and an alert set at 64,000 must fire when the market trades
        /// 64,000, not when a brick happens to end there (Cody, 2026-11-19). Indicator alerts are
        /// not touched by this; they read the indicator as drawn, on the bricks. Every other chart
        /// gets <see cref="AsDrawn"/>.
        /// </summary>
        internal static (Ohlcv NewBar, Ohlcv PreviousBar) OnTheMarket(WorkspaceState state, Ohlcv newBar, Ohlcv previousBar)
        {
            if (state.ChartStyle.IsBrickStyle())
                return state.TimeBars is { Count: >= 2 } real ? (real[^1], real[^2]) : (newBar, previousBar);
            return AsDrawn(state, newBar, previousBar);
        }

        /// <summary>
        /// The two bars as the chart draws them. On a Heikin-Ashi chart a price, candle or POC
        /// alert reads the Heikin-Ashi close — what TradingView fires an alert made on such a
        /// chart on, and what Cody asked for (2026-10-22: "if ha is on and a bar closes, speak
        /// that close"). The bars are found in <c>state.Data</c> by date; a caller that handed
        /// in bars the state does not hold gets them back unchanged.
        /// </summary>
        internal static (Ohlcv NewBar, Ohlcv PreviousBar) AsDrawn(WorkspaceState state, Ohlcv newBar, Ohlcv previousBar)
        {
            var data = state.Data;
            if (!state.IsHeikinAshi || data == null || data.Count < 2) return (newBar, previousBar);
            for (int i = data.Count - 1; i >= Math.Max(1, data.Count - 3); i--)
            {
                if (data[i].Date != newBar.Date) continue;
                if (data[i - 1].Date != previousBar.Date) break;
                var drawn = ChartMath.BarsAsDrawn(data, i, 2, isHeikinAshi: true);
                return drawn.Count == 2 ? (drawn[1], drawn[0]) : (newBar, previousBar);
            }
            return (newBar, previousBar);
        }

        /// <summary>
        /// Part D: evaluates an advanced-condition alert through the strategy tree
        /// evaluator. Edge-triggered: fires on the bar where the whole tree FIRST
        /// evaluates true; while it stays true, RepeatIfStillActive + Cooldown govern
        /// re-fires; when it goes false the trigger re-arms. (Tree alerts are the
        /// first alerts to actually honour RepeatIfStillActive/Cooldown — the simple
        /// rules rely on crossing semantics for natural edge behaviour.)
        /// </summary>
        private AlertFired? TryEvaluateTree(AlertDefinition alert, WorkspaceState state)
        {
            if (_conditionEvaluator == null || state.Data == null || state.Data.Count == 0)
                return null;

            var eval = _conditionEvaluator.Evaluate(alert.ConditionTree!, state.Data, state);

            // A leaf the evaluator could not answer is not the same as a market that did
            // not trigger, and until this was surfaced the two were indistinguishable:
            // the tree just stayed false forever while the user believed it was armed.
            // Reported once per alert; the gate re-arms when the alert is edited.
            string? degraded = _conditionEvaluator.LastDegradation;
            if (degraded != null && !eval.OverallTrue && _reportedDegradations.TryAdd(alert.Id, 0))
                EvaluationDegraded?.Invoke(alert, degraded);

            var prev = _treeState.TryGetValue(alert.Id, out var st)
                ? st : (WasTrue: false, LastFiredUtc: DateTime.MinValue);

            bool fire = eval.OverallTrue
                && (!prev.WasTrue
                    || (alert.RepeatIfStillActive && DateTime.UtcNow - prev.LastFiredUtc >= alert.Cooldown));

            _treeState[alert.Id] = (eval.OverallTrue, fire ? DateTime.UtcNow : prev.LastFiredUtc);
            if (!fire) return null;

            // Score-threshold trees speak their score ("7 of 9"); plain logic trees
            // just announce the conditions.
            string speech = eval.MaxScore > 0 && Math.Abs(eval.MaxScore - eval.Score) > 1e-9
                ? $"{alert.Name}: conditions met, score {eval.Score:0.#} of {eval.MaxScore:0.#}."
                : $"{alert.Name}: conditions met.";

            return new AlertFired(alert, eval.Score, null, speech);
        }

        private AlertFired? TryEvaluate(
            AlertDefinition alert,
            WorkspaceState state,
            Ohlcv newBar,
            Ohlcv previousBar,
            IReadOnlyDictionary<string, double> previousValues,
            (Ohlcv NewBar, Ohlcv PreviousBar) market)
        {
            // Part D: an advanced condition tree REPLACES the simple rule entirely.
            if (alert.ConditionTree != null)
                return TryEvaluateTree(alert, state);

            // A new drawn bar: read off the bars as drawn, not off a price.
            if (alert.Condition is AlertCondition.NewUpBar or AlertCondition.NewDownBar or AlertCondition.Reversal)
                return alert.Target == AlertTarget.Candle ? TryEvaluateNewBar(alert, state) : null;

            // Resolve current and previous values depending on target
            double currentValue;
            double prevValue;
            ChartSeries? subjectSeries = null;

            // The LIVE BAR, not the navigation cursor — see AlertOrchestrator.EvaluateAlerts for
            // the full account. Every read below that indexes a series uses this.
            int live = (state.Data?.Count ?? 0) - 1;

            if (alert.Target == AlertTarget.Price)
            {
                // A price TOUCH is the market trading the level, so it reads the real bar even on
                // a Heikin-Ashi chart. The Heikin-Ashi candle's open is an average of the candles
                // before it and its wick reaches that open, so its range can cover a level the
                // market never traded: Cody's "touches 61,450" fired with the market near 61,000,
                // reporting a Heikin-Ashi close of 61,712 (2026-11-22). Crossings keep reading the
                // Heikin-Ashi close, as Cody asked on 2026-10-22.
                if (alert.Condition == AlertCondition.Touches) (newBar, previousBar) = market;
                currentValue = newBar.Close;
                prevValue    = previousBar.Close;
            }
            else if (alert.Target == AlertTarget.Indicator && alert.IndicatorCode != null && alert.ComponentName != null)
            {
                // An indicator alert must watch the market, not wherever the user's arrow keys
                // have left the reading cursor.
                // The part may be left out: it is still computed, and the alerts dialog offers it
                // (Cody, 2026-11-17), so it is found among the left-out parts too.
                var series = SubjectSeries(alert, state);
                subjectSeries = series;
                var comp = series == null ? null : ComponentInclusion.Find(series.Config, alert.ComponentName);

                // The series is here but the component the alert reads is not: one the indicator no
                // longer has (Cipher B's Adaptive OB/OS, removed 2026-10-17 on Cody's report). This
                // returned null silently, so the alert stayed armed and could never fire; it now
                // says so once, like a lost comparison line.
                if (series != null && comp == null)
                    Degrade(alert, $"{(string.IsNullOrWhiteSpace(series.FriendlyName) ? series.IndicatorCode : series.FriendlyName)} has no {alert.ComponentName} any more, so this alert cannot fire"
                        + (Strategies.SignalCatalog.Retired.TryGetValue($"{series.IndicatorCode}.{alert.ComponentName}", out var retired) ? $" ({retired})" : ""));

                if (series == null || comp == null || live < 0 || live >= series.GetComponentData(comp.Name).Length) return null;
                currentValue = series.GetComponentData(comp.Name)[live];
                prevValue    = PreviousValue(previousValues, series, comp.Name);
                if (double.IsNaN(currentValue)) return null;
            }
            else if (alert.Target == AlertTarget.Candle)
            {
                currentValue = newBar.Close;
                prevValue    = previousBar.Close;
            }
            else if (alert.Target == AlertTarget.Poc)
            {
                // POC-crossing detection. Volume-profile POC is stable across adjacent bars so
                // compare the two consecutive closes against the CURRENT POC — a true cross
                // requires the prior close to have been on the opposite side. When no profile
                // is on the chart (ILevelService unregistered or no POC kind emitted) the alert
                // is a no-op rather than firing spuriously.
                double poc = ResolveNearestPoc(state, newBar.Close);
                if (double.IsNaN(poc)) return null;
                currentValue = newBar.Close;
                prevValue    = previousBar.Close;
                // Force the threshold on the alert to the resolved POC so CrossesAbove /
                // CrossesBelow evaluate against it even when the user configured a stale
                // threshold — POC is a moving target, not a fixed user input.
                alert = alert with { Threshold = poc };
            }
            else return null;

            // The LEVEL: the number the user typed, or — for "price touches the 50-week SMA" —
            // the line's value on the bar being evaluated. A crossing of a moving line compares
            // like with like: the previous close against the line's previous value, the
            // current close against its current one. A level that does not move is the same
            // number on both sides, which is exactly the fixed-threshold rule this used to be.
            double level     = alert.Threshold ?? 0;
            double prevLevel = level;
            string? lineName = null;
            if (alert.ComparesToLine() && alert.Target != AlertTarget.Poc
                && alert.Condition is AlertCondition.CrossesAbove or AlertCondition.CrossesBelow or AlertCondition.Touches)
            {
                var line = FindSeries(state, alert.LineIndicatorCode!, alert.LineSeriesId);
                var lineComp = line?.Components.FirstOrDefault(c =>
                    c.Name.Equals(alert.LineComponentName, StringComparison.OrdinalIgnoreCase));
                if (line == null && RetiredReason(alert.LineIndicatorCode, alert.LineComponentName) is { } retiredLine)
                    Degrade(alert, retiredLine);
                if (line == null || lineComp == null)
                {
                    Degrade(alert, $"the line it compares against, {alert.LineIndicatorCode} {alert.LineComponentName}, is not on this chart");
                    return null;
                }
                var lineData = line.GetComponentData(lineComp.Name);
                if (live < 1 || live >= lineData.Length || double.IsNaN(lineData[live])) return null;
                level = lineData[live];
                // An indicator's previous value is the previous TICK's (the crossover memory);
                // price's is the previous BAR's close. The line's previous value follows suit.
                //
                // On a chart built off the clock the price is the real bar's and the line is drawn
                // per brick, so the brick before is not "the bar before" this close: both sides of
                // the crossing are measured against the line's newest value.
                prevLevel = alert.Target == AlertTarget.Indicator
                    ? PreviousValue(previousValues, line, lineComp.Name)
                    : state.ChartStyle.IsBrickStyle() ? level
                    : lineData[live - 1];
                lineName = Alerts.AlertDescriptions.LineName(line, lineComp);
                // So the repeat test and the spoken description read the line's value.
                alert = alert with { Threshold = level };
            }

            bool known = !double.IsNaN(prevValue) && !double.IsNaN(prevLevel);
            bool range = CrossingsReadTheRange && lineName == null
                         && alert.Target is AlertTarget.Price or AlertTarget.Candle;
            bool triggered = alert.Condition switch
            {
                AlertCondition.CrossesAbove   => known && prevValue < prevLevel
                                                 && (currentValue >= level || (range && newBar.High >= level)),
                AlertCondition.CrossesBelow   => known && prevValue > prevLevel
                                                 && (currentValue <= level || (range && newBar.Low <= level)),
                AlertCondition.Touches        => alert.Target == AlertTarget.Indicator
                                                     // A value has no range: it touches by reaching or crossing, either way.
                                                     ? known && ((prevValue < prevLevel && currentValue >= level)
                                                              || (prevValue > prevLevel && currentValue <= level))
                                                     // A bar does: a wick through the level is a touch, from either side.
                                                     // So is a GAP over it — the previous close on one side, this
                                                     // bar wholly on the other — because the level was passed.
                                                     : (newBar.Low <= level && level <= newBar.High)
                                                       || (known && ((prevValue < prevLevel && newBar.Low > level)
                                                                  || (prevValue > prevLevel && newBar.High < level))),
                AlertCondition.PatternDetected => EvaluatePattern(alert, newBar, previousBar, state),
                // On an indicator, "changes direction" is the INDICATOR turning. It used to be the
                // candle-colour test below for every target, so an "SMA changes direction" alert
                // fired on every red candle after a green one and never when the SMA turned.
                AlertCondition.ChangesDirection => alert.Target == AlertTarget.Indicator
                                                     ? EvaluateComponentTurn(alert, state, live)
                                                     : EvaluateDirectionChange(newBar, previousBar),
                AlertCondition.TrendChange    => EvaluateTrendChange(alert, state, live),
                AlertCondition.EntersZone     => EvaluateZone(alert, state, live, entering: true),
                AlertCondition.ExitsZone      => EvaluateZone(alert, state, live, entering: false),
                // A Pine alertcondition's series: 1 where the script's condition holds. It fires
                // whenever the live bar is true, once for that bar (the gate below), as
                // TradingView's default "Once per bar" does.
                AlertCondition.IsTrue         => alert.Target == AlertTarget.Indicator && currentValue >= 0.5,
                _                             => false
            };

            // A crossing belongs to the bar it happened on, and must fire once for it.
            //
            // Both background monitors re-poll on a 60-second interval (HostedAlertMonitor:33,
            // LocalBackgroundMonitor:42) and fetch the last three bars, evaluating bars[^1]
            // against bars[^2]. The default timeframe is "1h". So for the whole hour the SAME
            // pair was compared, `prevBar.Close < threshold && newBar.Close >= threshold`
            // stayed true, and nothing recorded that the alert had already fired: up to 59
            // duplicate emails / Telegram messages / Discord posts / Web Push notifications for
            // one crossing, each an unbounded SmtpClient connect. Over a weekend on an equities
            // symbol the two frozen Friday bars re-fired indefinitely.
            //
            // The tree path has carried this edge state all along (_treeState.WasTrue at :128);
            // the simple path never did, despite HostedAlertMonitor:42-45's comment asserting
            // that it must.
            //
            // RepeatIfStillActive is deliberately exempt — re-announcing a level that is still
            // held is exactly what that flag is for, and alert.Cooldown paces it.
            bool alreadyFiredThisBar =
                _lastFiredBar.TryGetValue(alert.Id, out var firedFor) && firedFor == newBar.Date;
            if (triggered && alreadyFiredThisBar) triggered = false;

            // RepeatIfStillActive parity with tree alerts, for LEVEL conditions
            // only (a crossing has a well-defined "still active" side; patterns
            // and direction changes are instantaneous events with nothing to
            // repeat). Not triggered this bar, but the level condition still
            // holds and the cooldown elapsed → re-fire, exactly like a tree.
            if (!triggered && alert.RepeatIfStillActive && IsLevelStillActive(alert, currentValue)
                && _lastSimpleFire.TryGetValue(alert.Id, out var last)
                && DateTime.UtcNow - last >= alert.Cooldown)
            {
                triggered = true;
            }

            if (!triggered) return null;
            _lastSimpleFire[alert.Id] = DateTime.UtcNow;
            _lastFiredBar[alert.Id]   = newBar.Date;

            // A script's condition says the script's message, placeholders filled from this bar;
            // a 1 or a 0 is not worth saying.
            if (alert.Condition == AlertCondition.IsTrue)
            {
                string said = string.IsNullOrWhiteSpace(alert.Message)
                    ? "condition met."
                    : Alerts.ScriptAlertMessage.Fill(alert.Message!, state, subjectSeries, live, DateTime.UtcNow);
                return new AlertFired(alert, currentValue, double.IsNaN(prevValue) ? null : prevValue, $"{alert.Name}: {said}");
            }

            // Numbers as the add confirmation spoke them ("64,250.5"), not to six fixed decimals
            // ("64250.500000") — the alert must sound like the alert the user was told they set.
            string speechText = $"{alert.Name}: {DescribeCondition(alert, lineName)}. Current value {Alerts.AlertDescriptions.FormatForSpeech(currentValue)}";
            return new AlertFired(alert, currentValue, double.IsNaN(prevValue) ? null : prevValue, speechText);
        }

        // Last fire time per simple alert — powers RepeatIfStillActive/Cooldown.
        // Concurrent — see _previousTrends. This one is written on EVERY simple fire, so it
        // is the likeliest of the three to lose a race.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>
            _lastSimpleFire = new();

        // Timestamp of the bar a simple alert last fired for. This is the crossing-edge state
        // the simple path was missing; see the dedupe gate in TryEvaluate. Keyed on the bar's
        // own Date rather than a wall clock so a poll interval that is short relative to the
        // timeframe cannot re-announce the same crossing.
        // Concurrent — see _previousTrends. Written on every fire from any monitor thread.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>
            _lastFiredBar = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>One completed bar as drawn: what a new-bar alert compares and says.</summary>
        internal readonly record struct DrawnBar(DateTime Date, double Open, double Close, bool Up)
        {
            /// <summary>The same bar, wherever its end has got to: a Kagi line keeps growing after
            /// it is drawn, so its Close is not part of what it is.</summary>
            public bool SameBar(DrawnBar other) => Date == other.Date && Open == other.Open && Up == other.Up;
        }

        // The newest completed drawn bar each new-bar alert has seen, with the chart it saw it on.
        // A different chart (symbol, timeframe, type, box, Heikin-Ashi) starts it again silently,
        // so switching tabs never reads as a new bar.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Chart, DrawnBar Bar)>
            _lastDrawnBar = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The newest <paramref name="max"/> COMPLETED bars as drawn, oldest first. On a chart
        /// built off the clock every drawn bar is complete (the forming one is never drawn), and
        /// its direction is the builder's. On a time chart the newest candle is still forming, so
        /// the bars end at the one before it; Heikin-Ashi candles when that is on. Up = closed at
        /// or above the open, as "changes colour" judges a candle.
        /// </summary>
        internal static IReadOnlyList<DrawnBar> CompletedDrawnBars(WorkspaceState state, int max)
        {
            var data = state.Data;
            if (data == null || data.Count == 0) return Array.Empty<DrawnBar>();

            var bars = new List<DrawnBar>();
            if (state.ChartStyle.IsBrickStyle())
            {
                bool spans = state.BrickSpans.Length == data.Count;
                for (int i = Math.Max(0, data.Count - max); i < data.Count; i++)
                    bars.Add(new DrawnBar(data[i].Date, data[i].Open, data[i].Close,
                        spans ? state.BrickSpans[i].Up : data[i].Close >= data[i].Open));
                return bars;
            }

            if (data.Count < 2) return bars;
            foreach (var b in ChartMath.BarsAsDrawn(data, data.Count - 2, max, state.IsHeikinAshi))
                bars.Add(new DrawnBar(b.Date, b.Open, b.Close, b.Close >= b.Open));
            return bars;
        }

        /// <summary>
        /// New up bar, new down bar, reversal. Fires once for the bars completed since this alert
        /// last looked: the newest that matches is the one said. The first look only remembers
        /// where the chart is, and so does a look that cannot find the bar it remembered (history
        /// reloaded, the bricks rebuilt), since nothing in between can be told apart from noise.
        /// </summary>
        private AlertFired? TryEvaluateNewBar(AlertDefinition alert, WorkspaceState state)
        {
            const int lookBack = 200;
            var bars = CompletedDrawnBars(state, lookBack);
            if (bars.Count == 0) return null;

            string chart = $"{state.Identity}|{state.ChartStyle}|{state.BrickBoxSize}|{state.IsHeikinAshi}";
            var newest = bars[^1];
            bool known = _lastDrawnBar.TryGetValue(alert.Id, out var seen) && seen.Chart == chart;
            _lastDrawnBar[alert.Id] = (chart, newest);
            if (!known || seen.Bar.SameBar(newest)) return null;

            int from = -1;
            for (int i = bars.Count - 2; i >= 0; i--)
                if (bars[i].SameBar(seen.Bar)) { from = i; break; }
            if (from < 0) return null;

            DrawnBar? hit = null;
            for (int i = from + 1; i < bars.Count; i++)
            {
                bool match = alert.Condition switch
                {
                    AlertCondition.NewUpBar => bars[i].Up,
                    AlertCondition.NewDownBar => !bars[i].Up,
                    _ => bars[i].Up != bars[i - 1].Up,
                };
                if (match) hit = bars[i];
            }
            if (hit is not { } bar) return null;

            string noun = state.ChartStyle.IsBrickStyle() ? Charts.BuiltCharts.Noun(state.ChartStyle) : "candle";
            string what = $"new {(bar.Up ? "up" : "down")} {noun}, "
                        + $"{Alerts.AlertDescriptions.FormatForSpeech(bar.Open)} to {Alerts.AlertDescriptions.FormatForSpeech(bar.Close)}";
            string speech = alert.Condition == AlertCondition.Reversal
                ? $"{alert.Name}: reversal, {what}."
                : $"{alert.Name}: {what}.";
            return new AlertFired(alert, bar.Close, bar.Open, speech);
        }

        private static bool IsLevelStillActive(AlertDefinition alert, double currentValue) =>
            alert.Condition switch
            {
                AlertCondition.CrossesAbove => currentValue >= (alert.Threshold ?? 0),
                AlertCondition.CrossesBelow => currentValue <= (alert.Threshold ?? 0),
                _ => false,
            };

        private bool EvaluatePattern(AlertDefinition alert, Ohlcv current, Ohlcv previous, WorkspaceState state)
        {
            if (alert.Pattern == null) return false;

            // twoBarsAgo used to be passed as null here, which meant the four THREE-bar patterns —
            // morning star, evening star, three white soldiers, three black crows — could never be
            // detected on this path. An alert configured for any of them was silently dead: it
            // saved, it listed, it never fired. They are public API on AlertDefinition, so the UI
            // offering them was never the thing that made them reachable.
            // As drawn, like the two bars this was handed (AsDrawn): a Heikin-Ashi chart's
            // pattern is the Heikin-Ashi candles' pattern, as the arrow keys name it.
            // On a chart built off the clock the two bars are the real candles (OnTheMarket), and so is
            // the bar before them: a brick has no wicks to make a pattern from.
            var source = state.ChartStyle.IsBrickStyle() ? state.TimeBars : state.Data;
            var data = source == null ? null : ChartMath.SeriesAsDrawn(source, state.IsHeikinAshi);
            Ohlcv? twoBarsAgo = (data != null && data.Count >= 3) ? data[^3] : (Ohlcv?)null;

            var analysis = _patternAnalyzer.Analyze(current, previous, twoBarsAgo, data);
            return analysis.Pattern == alert.Pattern;
        }

        private static bool EvaluateDirectionChange(Ohlcv current, Ohlcv previous)
        {
            bool curBull  = current.Close >= current.Open;
            bool prevBull = previous.Close >= previous.Open;
            return curBull != prevBull;
        }

        private bool EvaluateTrendChange(AlertDefinition alert, WorkspaceState state, int live)
        {
            // Not offered by the alerts dialog — "changes direction" on an indicator is the same
            // question asked of the component itself, and is what the dialog offers. Kept for
            // alerts written by an older build or by hand. It reads the component the alert
            // names, at the live bar: Analyze read the first registered component at the
            // reading cursor.
            var series = SubjectSeries(alert, state);
            if (series == null) return false;
            var ctx = _contextAnalyzer.AnalyzeAt(series, alert.ComponentName, live);
            if (ctx == null) return false;

            // Only fire when trend direction actually changes (not simply "is non-flat").
            string key = $"{alert.Id}|{series.Id}";
            _previousTrends.TryGetValue(key, out var prevTrend);
            _previousTrends[key] = ctx.Trend;
            return ctx.Trend != TrendDirection.Flat && ctx.Trend != prevTrend;
        }

        /// <summary>
        /// The component's own direction turned on the live bar: its last step went the other
        /// way from the step before it. Flat steps are skipped rather than counted as a turn, so
        /// an SMA that rises, holds for a bar, and rises again has not changed direction.
        /// </summary>
        private bool EvaluateComponentTurn(AlertDefinition alert, WorkspaceState state, int live)
        {
            if (alert.ComponentName == null) return false;
            var series = SubjectSeries(alert, state);
            if (series == null) return false;
            var data = series.GetComponentData(alert.ComponentName);
            if (live < 2 || live >= data.Length) return false;

            double now = data[live] - data[live - 1];
            if (double.IsNaN(now) || now == 0) return false;
            // The last step that went anywhere. Bounded: a component that has been flat for
            // longer than this is not "turning", it is starting.
            for (int i = live - 1, steps = 0; i >= 1 && steps < 50; i--, steps++)
            {
                double before = data[i] - data[i - 1];
                if (double.IsNaN(before)) return false;
                if (before != 0) return Math.Sign(before) != Math.Sign(now);
            }
            return false;
        }

        private bool EvaluateZone(AlertDefinition alert, WorkspaceState state, int live, bool entering)
        {
            var series = SubjectSeries(alert, state);
            if (series == null) return false;

            // The zone is where the indicator's OWN overbought / oversold line says it is — the
            // levels it declares, as edited in Properties — read through the same helper the
            // alerts dialog offers zones from. It used to be IndicatorContextAnalyzer's
            // hardcoded table, at the reading cursor, for the first component it had a row for.
            string? comp = Alerts.AlertZones.ResolveComponent(series.Config, alert.ComponentName);
            double? threshold = alert.Zone is { } z && comp != null
                ? Alerts.AlertZones.Threshold(series.Config, comp, z)
                : null;
            if (threshold == null)
            {
                Degrade(alert, $"{series.FriendlyName} has no {DescribeZone(alert.Zone)} line, so this zone alert cannot fire");
                return false;
            }
            var data = series.GetComponentData(comp!);
            if (live < 0 || live >= data.Length || double.IsNaN(data[live])) return false;
            bool inZone = Alerts.AlertZones.IsIn(alert.Zone!.Value, data[live], threshold.Value);

            // A TRANSITION, not a level test.
            //
            // The body used to be `return entering ? inZone : !inZone;` — neither of the two
            // value parameters was referenced at all, and the comment above it ("if current is
            // in zone and prev was not (or vice versa)") described semantics the code did not
            // implement. So an EntersZone alert fired on EVERY bar the indicator sat in the
            // zone: RSI parked above 70 meant one alert per bar, spoken, until it came back
            // down. An ExitsZone alert fired on every bar it was NOT in the zone — i.e. almost
            // always. This was masked only by the modal being unable to set IndicatorCode at
            // all; any alert restored from an older alerts.json with one set would storm.
            //
            // Prior zone status is tracked per alert+series, exactly as EvaluateTrendChange
            // tracks prior trend.
            string key = $"{alert.Id}|{series.Id}";
            bool hadPrior = _previousZones.TryGetValue(key, out bool wasInZone);
            _previousZones[key] = inZone;

            // First evaluation has no "before", so there is no transition yet. Firing here is
            // what turns "RSI is overbought" into an alert the user never asked for, on the
            // first bar after they open the chart.
            if (!hadPrior) return false;

            return entering ? (inZone && !wasInZone) : (!inZone && wasInZone);
        }

        private static string DescribeZone(AlertZone? zone) => zone switch
        {
            AlertZone.Overbought => "overbought",
            AlertZone.Oversold   => "oversold",
            AlertZone.UpperBand  => "upper band zone",
            AlertZone.LowerBand  => "lower band zone",
            null                 => "zone",
            _                    => zone.ToString()!.ToLowerInvariant() + " zone",
        };

        /// <summary>
        /// Says ONCE per alert that it cannot fire — the line it compares against has left the
        /// chart, or the indicator has no such zone. Silence is otherwise indistinguishable from
        /// a market that never got there. Same gate the tree alerts' degradation uses.
        /// </summary>
        private void Degrade(AlertDefinition alert, string reason)
        {
            if (_reportedDegradations.TryAdd(alert.Id, 0))
                EvaluationDegraded?.Invoke(alert, reason);
        }

        /// <summary>
        /// The series an alert names. An alert that names an INSTANCE gets that instance or
        /// nothing — never "another series with the same code". The first version of this fell
        /// back to the first by code, so an alert on the SMA 50 whose series had been removed
        /// quietly watched the SMA 20 instead, and the background monitor (which builds an
        /// indicator's DEFAULTS when the tab no longer has it) watched an SMA 20 that was never
        /// on the chart at all: a different market from the one the user asked about, spoken as
        /// if it were theirs. Saved series keep their id across a reload
        /// (<c>RestoreSeriesFromSaved</c> passes <c>restoreId: config.Id</c>), so a strict match
        /// costs nothing on an ordinary restart. An alert that names only a code — every alert
        /// written before instances existed — keeps the first-by-code rule it was written under.
        /// </summary>
        internal static ChartSeries? FindSeries(WorkspaceState state, string code, string? seriesId)
        {
            if (!string.IsNullOrEmpty(seriesId))
                return state.ActiveSeries.FirstOrDefault(s =>
                    s.Id.Equals(seriesId, StringComparison.OrdinalIgnoreCase)
                    && s.IndicatorCode.Equals(code, StringComparison.OrdinalIgnoreCase));
            return state.ActiveSeries.FirstOrDefault(s =>
                s.IndicatorCode.Equals(code, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The series the alert's SUBJECT reads, saying once when the instance it names is gone
        /// — the same once-only announcement a lost line or a missing zone gets.
        /// </summary>
        private ChartSeries? SubjectSeries(AlertDefinition alert, WorkspaceState state)
        {
            if (alert.IndicatorCode == null) return null;
            var series = FindSeries(state, alert.IndicatorCode, alert.SeriesId);
            // An indicator that was REMOVED (Spider Lines, 2026-10-17) is on no chart and never
            // will be; without this the alert stayed armed in silence. Said first — "it is no
            // longer on this chart" is true but does not tell the user it is not coming back.
            if (series == null && RetiredReason(alert.IndicatorCode, alert.ComponentName) is { } retired)
                Degrade(alert, retired);
            if (series == null && !string.IsNullOrEmpty(alert.SeriesId))
                Degrade(alert, $"the {alert.IndicatorCode} it was set on is no longer on this chart, and a different {alert.IndicatorCode} will not be watched in its place");
            return series;
        }

        /// <summary>Why an alert's indicator (or the line it compares against) can never be read
        /// because the whole indicator was removed — component-specific when the component has an
        /// exact replacement — or null when it was not removed.</summary>
        internal static string? RetiredReason(string? code, string? component) =>
            !Indicators.RetiredIndicators.IsRetired(code) ? null
            : string.IsNullOrWhiteSpace(component) ? Indicators.RetiredIndicators.Reason(code)
            : Indicators.RetiredIndicators.SignalReason($"{code}.{component}");

        /// <summary>
        /// The crossover memory's key for ONE instance of an indicator. The code-keyed entry
        /// (<c>"Sma.Sma"</c>) is shared by an SMA 20 and an SMA 50 — whichever the snapshot
        /// wrote last wins — so an alert on the SMA 20 would compare its value against the SMA
        /// 50's previous one and announce a crossing that never happened. Every snapshot site
        /// writes this key beside the code key; the code key stays for older callers.
        /// </summary>
        public static string InstanceKey(ChartSeries series, string componentName) => $"#{series.Id}.{componentName}";

        private static double PreviousValue(IReadOnlyDictionary<string, double> previous, ChartSeries series, string componentName) =>
            previous.TryGetValue(InstanceKey(series, componentName), out var byInstance) ? byInstance
            : previous.TryGetValue($"{series.IndicatorCode}.{componentName}", out var byCode) ? byCode
            : double.NaN;

        /// <summary>
        /// Prior in-zone status per alert+series, so EnterZone/ExitsZone detect an actual
        /// crossing of the zone boundary rather than the level the indicator happens to sit at.
        /// Concurrent for the same reason as <c>_previousTrends</c>.
        /// </summary>
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _previousZones =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Resolve the nearest POC price from any registered volume-profile provider. Returns
        /// NaN when ILevelService is not wired or when no POC-kind level is emitted. The
        /// "nearest" selection uses absolute distance from the current close — a chart may
        /// have multiple POCs (e.g. VPVR + TPO) and the one closest to current price is the
        /// relevant cross target.
        /// </summary>
        private double ResolveNearestPoc(WorkspaceState state, double currentClose)
        {
            if (_levels == null) return double.NaN;
            var all = _levels.GetAllLevels(state.Data, state);
            double best = double.NaN;
            double bestDist = double.PositiveInfinity;
            foreach (var lvl in all)
            {
                if (lvl.Kind != LevelKind.Poc) continue;
                double dist = Math.Abs(lvl.Price - currentClose);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = lvl.Price;
                }
            }
            return best;
        }

        private static string DescribeCondition(AlertDefinition alert, string? lineName)
        {
            string level = Alerts.AlertDescriptions.FormatForSpeech(alert.Threshold ?? 0);
            string at = lineName != null ? $"{lineName} at {level}" : level;
            return alert.Condition switch
            {
                AlertCondition.CrossesAbove    => $"crossed above {at}",
                AlertCondition.CrossesBelow    => $"crossed below {at}",
                AlertCondition.Touches         => $"touched {at}",
                AlertCondition.PatternDetected => $"pattern {alert.Pattern} detected",
                AlertCondition.ChangesDirection => "direction changed",
                AlertCondition.TrendChange     => "trend changed",
                AlertCondition.EntersZone      => $"entered {alert.Zone} zone",
                AlertCondition.ExitsZone       => $"exited {alert.Zone} zone",
                AlertCondition.NewUpBar        => "new up bar",
                AlertCondition.NewDownBar      => "new down bar",
                AlertCondition.Reversal        => "reversal",
                AlertCondition.IsTrue          => "condition met",
                AlertCondition.CallsAlert      => "alert() called",
                _                              => alert.Condition.ToString()
            };
        }
    }
}
