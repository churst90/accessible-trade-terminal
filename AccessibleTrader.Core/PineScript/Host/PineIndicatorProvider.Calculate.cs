using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

public sealed partial class PineIndicatorProvider
{
    internal int CalculateRuns { get; private set; }

    // The orchestrator runs full recalculations and live ticks on pool threads, and one
    // provider serves every chart the script is on; _charts and each Runner are not
    // thread-safe, so every entry point holds _sync.
    public void Calculate(string code, ReadOnlySpan<Ohlcv> data,
        Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
    {
        lock (_sync) CalculateLocked(code, data, parameters, buffer);
    }

    private void CalculateLocked(string code, ReadOnlySpan<Ohlcv> data,
        Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
    {
        if (!string.Equals(code, Code, StringComparison.OrdinalIgnoreCase) || _metadata.Count == 0) return;
        CalculateRuns++;
        parameters ??= new();
        string chartKey = ChartKey(parameters);
        var state = GetState(chartKey);
        state.Stopped = false;
        state.StopReason = null;
        state.HasStopped = false;
        state.Runner = null;
        state.SeenCount = 0;
        state.ClosedDrawings = state.CurrentDrawings = ScriptDrawings.Empty;
        int bars = data.Length;
        if (bars == 0)
        {
            WriteOutputs(null, bars, buffer, bars);
            return;
        }
        if (PausedLocked(bars, buffer)) return;

        state.FirstBarDate = data[0].Date;
        var runner = PineRunner.Create(_bound, BuildOptions(parameters));
        if (runner.Unsupported.Count > 0)
        {
            WriteOutputs(runner, bars, buffer, bars);
            return;
        }

        bool historyFailure = false;
        var closed = new List<PineBar>(bars - 1);
        for (int i = 0; i < bars - 1; i++) closed.Add(ToPineBar(data[i]));
        if (closed.Count > 0) runner.RunHistory(closed);
        if (runner.Error is null)
        {
            state.ClosedDrawings = ScriptDrawings.Capture(runner, data);
            runner.UpdateForming(ToPineBar(data[bars - 1]));
        }
        else
            historyFailure = true;
        WriteLog(chartKey, parameters, data[0].Date, runner);
        SayReads(parameters, runner);
        DeliverAlertCalls(state, parameters, runner, data[bars - 1].Date,
            bars >= 2 ? data[bars - 2].Date : null);

        if (runner.Error is { } error)
        {
            int stopBar = Math.Clamp(error.BarIndex < 0 ? bars - 1 : error.BarIndex, 0, bars - 1);
            state.Stopped = true;
            state.HasStopped = true;
            state.StopBarIndex = stopBar;
            state.StopReason = ShortReason(error.Code);
            state.Runner = null;
            state.SeenCount = bars;
            state.ClosedDrawings = state.CurrentDrawings = ScriptDrawings.Empty;
            WriteOutputs(runner, bars, buffer, stopBar);
            ReportError(error, data, historyFailure, chartKey, parameters, state);
            return;
        }

        state.Runner = runner;
        state.SeenCount = bars;
        state.CurrentDrawings = ScriptDrawings.Capture(runner, data);
        WriteOutputs(runner, bars, buffer, bars);
    }

    public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data,
        Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
    {
        lock (_sync) UpdateLastLocked(code, data, parameters, buffer);
    }

    private void UpdateLastLocked(string code, ReadOnlySpan<Ohlcv> data,
        Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
    {
        if (!string.Equals(code, Code, StringComparison.OrdinalIgnoreCase) || _metadata.Count == 0) return;
        parameters ??= new();
        int bars = data.Length;
        string chartKey = ChartKey(parameters);
        var state = GetState(chartKey);
        if (state.Stopped)
        {
            WriteStoppedTail(buffer, bars);
            return;
        }
        if (bars == 0) return;
        if (state.Runner is null || state.SeenCount == 0 || state.FirstBarDate != data[0].Date)
        {
            CalculateLocked(code, data, parameters, buffer);
            return;
        }

        var runner = state.Runner;
        int committed = runner.CommittedBars.Count;
        bool historyPhase = false;
        DateTime reran;
        DateTime? closed = null;
        if (bars == state.SeenCount)
        {
            reran = data[bars - 1].Date;
            runner.UpdateForming(ToPineBar(data[bars - 1]));
        }
        else if (bars == committed + 2)
        {
            reran = data[bars - 2].Date;
            closed = reran;
            runner.CloseBar(ToPineBar(data[bars - 2]));
            if (runner.Error is null)
            {
                state.ClosedDrawings = ScriptDrawings.Capture(runner, data);
                runner.UpdateForming(ToPineBar(data[bars - 1]));
            }
        }
        else
        {
            CalculateLocked(code, data, parameters, buffer);
            return;
        }
        WriteLog(chartKey, parameters, reran, runner);
        SayReads(parameters, runner);
        DeliverAlertCalls(state, parameters, runner, data[bars - 1].Date, closed);

        if (runner.Error is { } error)
        {
            int stopBar = Math.Clamp(error.BarIndex < 0 ? bars - 1 : error.BarIndex, 0, bars - 1);
            state.Stopped = true;
            state.HasStopped = true;
            state.StopBarIndex = stopBar;
            state.StopReason = ShortReason(error.Code);
            state.Runner = null;
            state.SeenCount = bars;
            state.ClosedDrawings = state.CurrentDrawings = ScriptDrawings.Empty;
            WriteOutputs(runner, bars, buffer, stopBar);
            ReportError(error, data, historyPhase, chartKey, parameters, state);
            return;
        }

        state.SeenCount = bars;
        state.CurrentDrawings = ScriptDrawings.Capture(runner, data);
        WriteOutputs(runner, bars, buffer, bars);
    }

    // log.* messages go to the script's log, replacing what this chart's earlier runs wrote from
    // the first bar this run computed; the first error of the session is said once.
    private void WriteLog(string chartKey, IReadOnlyDictionary<string, object> parameters, DateTime fromBar, PineRunner runner)
    {
        if (_log is null) return;
        if (_log.Replace(chartKey, ChartLabel(parameters), DateTime.SpecifyKind(fromBar, DateTimeKind.Utc), runner.Logs))
            _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Error, PineScriptLog.ErrorSentence(Name),
                Interrupt: false, IsUserInitiated: false, Channel: SpeechChannel.Interface));
    }

    // "BTC_USDT 1h, MEXC": the chart as the log's Chart column names it.
    internal static string ChartLabel(IReadOnlyDictionary<string, object> parameters)
    {
        static string Get(IReadOnlyDictionary<string, object> p, string key)
            => p.TryGetValue(key, out var v) && v is string s ? s : "";
        string label = (Get(parameters, "__symbol") + " " + Get(parameters, "__timeframe")).Trim();
        string venue = Get(parameters, "__provider");
        if (label.Length == 0) label = "This chart";
        return venue.Length > 0 ? label + ", " + venue : label;
    }

    public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;

    public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data,
        IReadOnlyDictionary<string, double[]> calculatedResults, int index, Dictionary<string, object> parameters)
        => string.Empty;

    // Input settings a chart no longer uses are dropped once a chart has more than this many.
    internal const int MaxInputVariantsPerChart = 4;

    /// <summary>Hidden parameter the orchestrator sets on a run the user asked for (Apply): a stop
    /// is said again even if an earlier run on the same settings said it.</summary>
    public const string UserRunKey = "__user_run";
    private long _stateClock;

    private ChartState GetState(string chartKey)
    {
        if (_charts.TryGetValue(chartKey, out var state))
            state.LastUsed = ++_stateClock;
        else
        {
            state = new ChartState { LastUsed = ++_stateClock };
            _charts[chartKey] = state;
            string chart = chartKey[..chartKey.IndexOf('#')];
            var variants = _charts.Where(kv => kv.Key.StartsWith(chart + "#", StringComparison.Ordinal)).ToList();
            foreach (var old in variants.OrderBy(kv => kv.Value.LastUsed).Take(variants.Count - MaxInputVariantsPerChart))
                _charts.Remove(old.Key);
        }
        return state;
    }

    // One runner per chart and per set of input values: the same script twice on one chart with
    // different inputs must not share a runner.
    internal static string ChartKey(IReadOnlyDictionary<string, object> parameters)
    {
        static string Get(IReadOnlyDictionary<string, object> p, string key)
            => p.TryGetValue(key, out var v) && v is string s ? s : "";
        var inputs = parameters
            .Where(kv => kv.Key.StartsWith(PineInputs.KeyPrefix, StringComparison.Ordinal))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => kv.Key + "=" + Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
        return Get(parameters, "__symbol") + "|" + Get(parameters, "__provider") + "|"
             + Get(parameters, "__timeframe") + "|" + Get(parameters, "__market") + "#"
             + string.Join("\u001f", inputs);
    }

    // The template's overrides (tests, the self-check) with the chart's input values on top.
    private static IReadOnlyDictionary<string, object?>? InputOverrides(
        IReadOnlyDictionary<string, object?>? template, IReadOnlyDictionary<string, object> parameters)
    {
        Dictionary<string, object?>? merged = null;
        foreach (var kv in parameters)
        {
            if (!kv.Key.StartsWith(PineInputs.KeyPrefix, StringComparison.Ordinal)) continue;
            merged ??= template is null ? new(StringComparer.Ordinal) : new(template, StringComparer.Ordinal);
            merged[kv.Key] = kv.Value;
        }
        return merged ?? template;
    }

    internal int ChartStateCount
    {
        get { lock (_sync) return _charts.Count; }
    }

    internal bool HasChartState(IReadOnlyDictionary<string, object> parameters)
    {
        lock (_sync) return _charts.ContainsKey(ChartKey(parameters));
    }

    internal string? StoppedChartKey
    {
        get { lock (_sync) return _charts.Where(kv => kv.Value.Stopped).Select(kv => kv.Key).FirstOrDefault(); }
    }
    public bool TryGetStopped(string code, IReadOnlyDictionary<string, object> parameters,
        out string? reason, out int barIndex)
    {
        reason = null;
        barIndex = -1;
        if (!string.Equals(code, Code, StringComparison.OrdinalIgnoreCase)) return false;
        lock (_sync)
        {
            if (!_charts.TryGetValue(ChartKey(parameters), out var state) || !state.Stopped) return false;
            reason = state.StopReason;
            barIndex = state.StopBarIndex;
            return true;
        }
    }

    /// <summary>
    /// What the script has drawn on the chart these parameters name. Closed holds what was there when the last bar
    /// closed (what the app reads out and lists); Current adds the forming bar's (what it paints). False when the
    /// script is not on that chart or has stopped.
    /// </summary>
    public bool TryGetDrawings(string code, IReadOnlyDictionary<string, object> parameters,
        out ScriptDrawings closed, out ScriptDrawings current)
    {
        closed = current = ScriptDrawings.Empty;
        if (!string.Equals(code, Code, StringComparison.OrdinalIgnoreCase)) return false;
        lock (_sync)
        {
            if (!_charts.TryGetValue(ChartKey(parameters), out var state) || state.Runner is null) return false;
            closed = state.ClosedDrawings;
            current = state.CurrentDrawings;
            return true;
        }
    }

    /// <summary>
    /// What a script learns of the chart's symbol. A pair's quote is the currency its prices are in
    /// (<c>syminfo.currency</c>), its base the asset (<c>syminfo.basecurrency</c>). A symbol whose quote is
    /// not recognised (AAPL) leaves both na. Null when no symbol is given.
    /// </summary>
    internal static PineSymbolInfo? ChartSymbol(string? symbolText)
    {
        if (string.IsNullOrWhiteSpace(symbolText)) return null;
        var pair = SymbolAssets.Split(symbolText);
        return new PineSymbolInfo
        {
            TickerId = symbolText,
            Ticker = symbolText,
            Currency = pair.Recognised ? pair.Quote : null,
            BaseCurrency = pair.Recognised ? pair.Base : null,
        };
    }

    private PineRuntimeOptions BuildOptions(Dictionary<string, object> parameters)
    {
        var t = _optionTemplate;
        string period = "60";
        int multiplier = 60;
        if (parameters.TryGetValue("__timeframe", out var tfObj) && tfObj is string tf)
            (multiplier, period) = TimeframePeriod(tf) ?? (multiplier, period);

        PineSymbolInfo? symbol = parameters.TryGetValue("__symbol", out var symObj) && symObj is string symbolText
            ? ChartSymbol(symbolText) : null;

        // The chart's own bars at other timeframes, from the venue the chart shows: lower ones, and daily
        // and longer ones for the periods before the chart's first bar.
        // Other symbols, from the chart's venue or another connected venue that lists them.
        Func<string, IReadOnlyList<PineBar>?>? otherBars = null;
        Func<string, string, PineSymbolAnswer>? symbolBars = null;
        string chartVenue = parameters.TryGetValue("__provider", out var venueObj) && venueObj is string v ? v.Trim() : "";
        if (_lowerBars is not null && symbol is not null
            && parameters.TryGetValue("__provider", out var providerObj) && providerObj is string provider
            && !string.IsNullOrWhiteSpace(provider))
        {
            string market = parameters.TryGetValue("__market", out var marketObj) && marketObj is string m ? m : "";
            otherBars = _lowerBars.For(market, provider, symbol.TickerId!);
            symbolBars = _lowerBars.SymbolsFor(market, provider);
        }

        return new PineRuntimeOptions
        {
            TimeframeMultiplier = multiplier,
            TimeframePeriod = period,
            TimeZone = t?.TimeZone ?? "Etc/UTC",
            MinTick = t?.MinTick ?? double.NaN,
            SymbolInfo = symbol,
            Chart = t?.Chart,
            InputOverrides = InputOverrides(t?.InputOverrides, parameters),
            MaxStepsPerBar = t?.MaxStepsPerBar ?? 2_000_000,
            MaxCollectionElements = t?.MaxCollectionElements ?? 100_000,
            MaxHistory = t?.MaxHistory ?? 5_000,
            HistoryTimeBudget = t?.HistoryTimeBudget ?? TimeSpan.FromSeconds(5),
            UpdateTimeBudget = t?.UpdateTimeBudget ?? TimeSpan.FromMilliseconds(100),
            BarTimeBudget = t?.BarTimeBudget ?? TimeSpan.FromMilliseconds(500),
            WallLimitOverride = t?.WallLimitOverride,
            Now = t?.Now,
            CancellationToken = t?.CancellationToken ?? CancellationToken.None,
            DisableFastPaths = t?.DisableFastPaths ?? false,
            LowerBars = otherBars ?? t?.LowerBars,
            HigherBars = otherBars ?? t?.HigherBars,
            SymbolBars = symbolBars ?? t?.SymbolBars,
            NamesOtherVenue = (symbolBars ?? t?.SymbolBars) is not null && chartVenue.Length > 0
                ? prefix => PineSymbolResolver.NamesOtherVenue(prefix, chartVenue)
                : t?.NamesOtherVenue,
        };
    }

    /// <summary>A chart timeframe as Pine's <c>timeframe.period</c> spells it ("1", "60", "1D",
    /// "1W", "1M", "30S") with its multiplier; null when the text is not a timeframe.</summary>
    internal static (int Multiplier, string Period)? TimeframePeriod(string? tf)
    {
        if (string.IsNullOrWhiteSpace(tf)) return null;
        long ms = AccessibleTrader.Sdk.Models.TimeframeUtility.ToMilliseconds(tf);
        if (ms > 0)
        {
            long seconds = ms / 1000L;
            int m;
            if (seconds % 2_592_000 == 0) { m = (int)(seconds / 2_592_000); return (m, m + "M"); }
            if (seconds % 604_800 == 0) { m = (int)(seconds / 604_800); return (m, m + "W"); }
            if (seconds % 86_400 == 0) { m = (int)(seconds / 86_400); return (m, m + "D"); }
            if (seconds % 60 == 0) { m = (int)(seconds / 60); return (m, m.ToString(CultureInfo.InvariantCulture)); }
            m = (int)Math.Max(1, seconds);
            return (m, m + "S");
        }
        if (int.TryParse(tf, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mins) && mins > 0)
            return (mins, mins.ToString(CultureInfo.InvariantCulture));
        return null;
    }

    private static PineBar ToPineBar(Ohlcv bar)
    {
        long time = new DateTimeOffset(DateTime.SpecifyKind(bar.Date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        return new PineBar(time, bar.Open, bar.High, bar.Low, bar.Close, bar.Volume);
    }

    private static double[] Shifted(IReadOnlyList<double>? source, int bars, int offset, int clipFrom)
    {
        var result = new double[bars];
        Array.Fill(result, double.NaN);
        if (source == null) return result;
        for (int i = 0; i < source.Count && i < bars; i++)
        {
            int j = i + offset;
            if (j < 0 || j >= bars || j >= clipFrom) continue;
            result[j] = source[i];
        }
        return result;
    }

    private static double[] ShiftedColours(IReadOnlyList<uint?>? source, int bars, int offset, int clipFrom)
    {
        var result = new double[bars];
        Array.Fill(result, double.NaN);
        if (source == null) return result;
        for (int i = 0; i < source.Count && i < bars; i++)
        {
            int j = i + offset;
            if (j < 0 || j >= bars || j >= clipFrom) continue;
            result[j] = source[i] is { } c ? (double)c : double.NaN;
        }
        return result;
    }

    private static double[] ArrowColours(double[] values)
    {
        double up = PineOutputDefaults.ArrowUpColour;
        double down = PineOutputDefaults.ArrowDownColour;
        var result = new double[values.Length];
        for (int i = 0; i < values.Length; i++)
            result[i] = values[i] > 0 ? up : values[i] < 0 ? down : double.NaN;
        return result;
    }

    private static void WriteSpan(IIndicatorResultBuffer buffer, string name, double[] values)
    {
        var span = buffer.GetComponentSpan(name);
        int n = Math.Min(span.Length, values.Length);
        for (int i = 0; i < n; i++) span[i] = values[i];
        for (int i = n; i < span.Length; i++) span[i] = double.NaN;
    }

    // The hidden part of a script that only draws: one na per bar, so the series has a line for every bar.
    private static double[] EmptyColumn(int bars)
    {
        var column = new double[bars];
        Array.Fill(column, double.NaN);
        return column;
    }

    private void WriteOutputs(PineRunner? runner, int bars, IIndicatorResultBuffer buffer, int clipFrom)
    {
        if (_callsAlert && _metadata.Count > 0)
            WriteSpan(buffer, AlertCallsComponent, AlertCallColumn(runner, bars, clipFrom));
        if (_drawingsOnly) WriteSpan(buffer, DrawingsComponent, EmptyColumn(bars));
        foreach (var binding in _bindings)
        {
            if (!binding.IsFill)
            {
                PinePlotSeries? plot = runner != null && binding.OutputId >= 0 && binding.OutputId < runner.Plots.Count
                    ? runner.Plots[binding.OutputId] : null;
                double[] values;
                if (binding.ZeroMeansNoDraw && plot is not null)
                {
                    var raw = new List<double>(plot.Values.Count);
                    foreach (var v in plot.Values) raw.Add(v == 0 ? double.NaN : v);
                    values = Shifted(raw, bars, binding.Offset, clipFrom);
                }
                else values = Shifted(plot?.Values, bars, binding.Offset, clipFrom);
                WriteSpan(buffer, binding.Name, values);

                if (binding.Kind is PinePlotKind.Candle or PinePlotKind.OhlcBar)
                {
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Open,
                        Shifted(plot?.Open, bars, binding.Offset, clipFrom));
                    WriteSpan(buffer, binding.Name + ComponentCompanions.High,
                        Shifted(plot?.High, bars, binding.Offset, clipFrom));
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Low,
                        Shifted(plot?.Low, bars, binding.Offset, clipFrom));
                }
                if (binding.HasColour)
                {
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Argb,
                        ShiftedColours(plot?.Colours, bars, binding.Offset, clipFrom));
                }
                else if (binding.Kind == PinePlotKind.Arrow)
                {
                    // No colorup/colordown given: TradingView's default up and down colours, per bar,
                    // so the shared arrow renderer (built-in arrows use it too) needs no second rule.
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Argb, ArrowColours(values));
                }
            }
            else
            {
                var nan = new double[bars];
                Array.Fill(nan, double.NaN);
                WriteSpan(buffer, binding.Name, nan);

                PineFill? fill = runner != null && binding.OutputId >= 0 && binding.OutputId < runner.Fills.Count
                    ? runner.Fills[binding.OutputId] : null;
                if (binding.IsGradient)
                {
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Argb,
                        ShiftedColours(fill?.TopColours, bars, 0, clipFrom));
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Argb2,
                        ShiftedColours(fill?.BottomColours, bars, 0, clipFrom));
                    WriteSpan(buffer, binding.Name + "_top",
                        Shifted(fill?.TopValues, bars, 0, clipFrom));
                    WriteSpan(buffer, binding.Name + "_bottom",
                        Shifted(fill?.BottomValues, bars, 0, clipFrom));
                }
                else
                {
                    double[] colours;
                    if (fill is { HasColour: true })
                        colours = ShiftedColours(fill.Colours, bars, 0, clipFrom);
                    else
                    {
                        colours = new double[bars];
                        double fallback = (double)PineOutputDefaults.FillColour;
                        for (int i = 0; i < bars; i++) colours[i] = i < clipFrom ? fallback : double.NaN;
                    }
                    WriteSpan(buffer, binding.Name + ComponentCompanions.Argb, colours);
                }
            }
        }
    }

    private void WriteStoppedTail(IIndicatorResultBuffer buffer, int bars)
    {
        if (bars <= 0) return;
        int last = bars - 1;
        if (_callsAlert && _metadata.Count > 0) buffer.SetValue(AlertCallsComponent, last, double.NaN);
        if (_drawingsOnly) buffer.SetValue(DrawingsComponent, last, double.NaN);
        foreach (var binding in _bindings)
        {
            buffer.SetValue(binding.Name, last, double.NaN);
            if (!binding.IsFill)
            {
                if (binding.Kind is PinePlotKind.Candle or PinePlotKind.OhlcBar)
                {
                    buffer.SetValue(binding.Name + ComponentCompanions.Open, last, double.NaN);
                    buffer.SetValue(binding.Name + ComponentCompanions.High, last, double.NaN);
                    buffer.SetValue(binding.Name + ComponentCompanions.Low, last, double.NaN);
                }
                if (binding.HasColour || binding.Kind == PinePlotKind.Arrow)
                    buffer.SetValue(binding.Name + ComponentCompanions.Argb, last, double.NaN);
            }
            else
            {
                buffer.SetValue(binding.Name + ComponentCompanions.Argb, last, double.NaN);
                if (binding.IsGradient)
                {
                    buffer.SetValue(binding.Name + ComponentCompanions.Argb2, last, double.NaN);
                    buffer.SetValue(binding.Name + "_top", last, double.NaN);
                    buffer.SetValue(binding.Name + "_bottom", last, double.NaN);
                }
            }
        }
    }

    private static string ShortReason(string code) => code switch
    {
        PineErrorCodes.StepBudget => "step limit",
        PineErrorCodes.TimeBudget => "time limit",
        PineErrorCodes.BarTimeBudget => "time limit",
        PineErrorCodes.ServerBusy => "computer busy",
        PineErrorCodes.Cancelled => "cancelled",
        _ => "runtime error",
    };

    private void ReportError(PineRuntimeError error, ReadOnlySpan<Ohlcv> data, bool historyPhase,
        string chartKey, Dictionary<string, object> parameters, ChartState state)
    {
        string cause = error.Code + "|" + error.Line + "|" + (historyPhase ? "H" : "L") + "|" + error.Message;
        if (!_reportedCauses.Add(chartKey + "|" + cause) && !parameters.ContainsKey(UserRunKey)) return;

        string name = Name;
        string text;
        if (error.Code == PineErrorCodes.StepBudget)
        {
            int limit = _optionTemplate?.MaxStepsPerBar ?? 2_000_000;
            text = $"{name} stopped on {DateAt(data, state.StopBarIndex)}: one bar used more than {StepsWords(limit)} steps, probably a loop (line {error.Line}).";
        }
        else if (error.Code == PineErrorCodes.BarTimeBudget)
        {
            var limit = _optionTemplate?.BarTimeBudget ?? TimeSpan.FromMilliseconds(500);
            text = $"{name} stopped on {DateAt(data, state.StopBarIndex)}: one bar took more than {DurationWords(limit)}, probably a loop (line {error.Line}).";
        }
        else if (error.Code == PineErrorCodes.ServerBusy)
        {
            var budget = historyPhase
                ? _optionTemplate?.HistoryTimeBudget ?? TimeSpan.FromSeconds(5)
                : _optionTemplate?.UpdateTimeBudget ?? TimeSpan.FromMilliseconds(100);
            text = $"{name} stopped: the computer was too busy to finish it in {DurationWords(PineRunContext.WallLimit(budget, _optionTemplate?.WallLimitOverride))}. " +
                   "Press Recalculate to try again.";
        }
        else if (error.Code == PineErrorCodes.TimeBudget)
        {
            if (historyPhase)
            {
                var budget = _optionTemplate?.HistoryTimeBudget ?? TimeSpan.FromSeconds(5);
                string kept = state.StopBarIndex > 0 && state.StopBarIndex - 1 < data.Length
                    ? $"It shows values up to {DateAt(data, state.StopBarIndex - 1)}."
                    : "It shows nothing.";
                text = $"{name} stopped: calculating its history took more than {DurationWords(budget)}. {kept}";
            }
            else
            {
                var budget = _optionTemplate?.UpdateTimeBudget ?? TimeSpan.FromMilliseconds(100);
                text = $"{name} stopped updating on the live bar: one update took more than {DurationWords(budget)}. " +
                       "Closed bars are kept. Press Recalculate or change an input to try again.";
            }
        }
        else
        {
            string reason = error.Message;
            int suffix = reason.LastIndexOf(", on bar ", StringComparison.Ordinal);
            if (suffix > 0) reason = reason[..suffix];
            reason = reason.TrimEnd().TrimEnd('.');
            text = $"{name} stopped on {DateAt(data, state.StopBarIndex)} at line {error.Line}: {reason}. " +
                   "It keeps its values up to the bar before.";
        }

        if (PineStopBatch.Active)
            PineStopBatch.Add(name, text, _eventBus, _journal);
        else
            _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Error, text,
                Interrupt: false, IsUserInitiated: false, Channel: SpeechChannel.Interface));
        string? symbol = parameters.TryGetValue("__symbol", out var s) && s is string sym ? sym : null;
        _journal?.Add(new JournalEntry(DateTime.UtcNow, JournalEntryKind.Error, "Pine Script", symbol, text));
    }

    /// <summary>The bar's date as the rest of the app says it: the date alone on a daily chart,
    /// date and clock intraday, in the user's speech clock and zone.</summary>
    private static string DateAt(ReadOnlySpan<Ohlcv> data, int index)
    {
        if (data.Length == 0) return "the first bar";
        int i = Math.Clamp(index, 0, data.Length - 1);
        int barSeconds = data.Length >= 2 && data[1].Date > data[0].Date
            ? (int)Math.Min(int.MaxValue, (data[1].Date - data[0].Date).TotalSeconds)
            : 86400;
        return PlaybackNarration.DateText(data[i].Date, barSeconds);
    }

    private static string StepsWords(int limit)
    {
        if (limit >= 1_000_000 && limit % 1_000_000 == 0)
            return (limit / 1_000_000).ToString(CultureInfo.InvariantCulture) + " million";
        if (limit >= 1_000 && limit % 1_000 == 0)
            return (limit / 1_000).ToString(CultureInfo.InvariantCulture) + " thousand";
        return limit.ToString("N0", CultureInfo.InvariantCulture);
    }

    private static string DurationWords(TimeSpan span)
    {
        if (span.TotalSeconds >= 1 && Math.Abs(span.TotalSeconds - Math.Round(span.TotalSeconds)) < 1e-9)
            return ((long)Math.Round(span.TotalSeconds)).ToString(CultureInfo.InvariantCulture) + " seconds";
        return ((long)Math.Round(span.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture) + " milliseconds";
    }
}
