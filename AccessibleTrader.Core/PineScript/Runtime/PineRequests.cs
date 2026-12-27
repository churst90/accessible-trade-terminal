using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

// request.security, phase 9 first part: the chart's own symbol at its own or a higher timeframe.
//
// A higher timeframe is answered by a second runner of the same script (one per timeframe), fed
// higher-timeframe bars built from the chart's own bars. That runner runs the whole script; where it
// meets a request.security call for its own timeframe it works the expression out and records the
// value for that call. The chart's runner reads the value back by the call's place in the script
// (its frame path and its number in the lowering, the same in both runners).
//
// History follows TradingView's lookahead rules: with lookahead off, a higher-timeframe bar's value
// shows on the last chart bar inside it, and the chart bars before that show the bar before; with
// lookahead on, every chart bar inside shows the finished bar. On live bars the value is the forming
// higher-timeframe bar's, either way.
internal sealed class PineRequestSite
{
    public required int Id { get; init; }
    public required int StateIndex { get; init; }
    public required PineEval Symbol { get; init; }
    public required PineEval Timeframe { get; init; }
    public required PineEval Expression { get; init; }
    public PineEval? Gaps { get; init; }
    public PineEval? Lookahead { get; init; }
    public PineEval? Currency { get; init; }
    public PineEval? IgnoreInvalidTimeframe { get; init; }
    // request.security_lower_tf: the call gives an array of values (a tuple of arrays for a tuple), and
    // Fallback is one value's.
    public bool LowerTf { get; init; }
    public required PineValue Fallback { get; init; }
    public required int Line { get; init; }
    public required int Column { get; init; }
    // Per frame: the call's key and the run (PineRunContext.ExecutionId) it last met.
    private sealed class SiteState
    {
        public required string Key { get; init; }
        public long EvaluatedFor { get; set; } = -1;
        // The arguments last counted against the request limit, so a call is counted only when they change.
        public bool Counted;
        public string? Symbol, Timeframe, Currency;
        public bool Gaps, Lookahead;
    }

    // TradingView works a request's expression out on every bar of the requested data, whatever the
    // branches around the call do there, and inside a function whether or not the function was
    // called on that bar. After each bar's run, every call the bar skipped is worked out now: on a
    // runner answering a request, and on the chart's runner for a request at the chart's own timeframe
    // (the others are worked out by the runners answering them). A call in a function that has never
    // been called has no frame yet, so it starts on the bar the function first runs.
    public static void CatchUpAll(PineFrame frame)
    {
        foreach (var site in frame.Layout.RequestSites) site.CatchUp(frame);
        var children = frame.Children;
        for (int i = 0; i < children.Length; i++)
            if (children[i] is { Layout.HasRequests: true } child) CatchUpAll(child);
    }

    private void CatchUp(PineFrame frame)
    {
        if (frame.States[StateIndex] is SiteState { } state && state.EvaluatedFor == frame.Run.ExecutionId) return;
        Evaluate(frame, catchingUp: true);
    }

    public PineValue Evaluate(PineFrame frame) => Evaluate(frame, catchingUp: false);

    private PineValue Evaluate(PineFrame frame, bool catchingUp)
    {
        var run = frame.Run;
        var siteState = frame.States[StateIndex] as SiteState
            ?? (SiteState)(frame.States[StateIndex] = new SiteState
            {
                Key = frame.Path + "#" + Id.ToString(CultureInfo.InvariantCulture),
            });
        siteState.EvaluatedFor = run.ExecutionId;
        string key = siteState.Key;
        string? symbol = Symbol(frame).AsString;
        string? timeframe = Timeframe(frame).AsString;
        bool gapsOn = Gaps is not null && Gaps(frame).AsString == "gaps_on";
        bool lookaheadOn = Lookahead is not null && Lookahead(frame).AsString == "lookahead_on";
        string? currency = Currency?.Invoke(frame).AsString;
        run.SourceLine = Line;
        run.SourceColumn = Column;
        if (!siteState.Counted || siteState.Symbol != symbol || siteState.Timeframe != timeframe
            || siteState.Gaps != gapsOn || siteState.Lookahead != lookaheadOn || siteState.Currency != currency)
        {
            run.CountRequest(Name, string.Join("|", Name, Id.ToString(CultureInfo.InvariantCulture), symbol,
                timeframe, gapsOn ? "g" : "", lookaheadOn ? "l" : "", currency));
            siteState.Counted = true;
            siteState.Symbol = symbol;
            siteState.Timeframe = timeframe;
            siteState.Gaps = gapsOn;
            siteState.Lookahead = lookaheadOn;
            siteState.Currency = currency;
        }

        var options = run.Options;
        var id = string.IsNullOrWhiteSpace(symbol) ? null : PineTickerId.Parse(symbol);
        var answer = PineRequestState.Classify(options, id, timeframe, currency, out var spec);
        bool answering = options.Request is not null;
        if (!answering && options.RequestsInline) NoteForCheck(run, id, answer, currency);
        if (answer != PineRequestAnswer.Same && !answering && options.RequestsInline)
            answer = PineRequestAnswer.Same;
        // Heikin Ashi bars at the chart's own timeframe come from a feed too. A runner answering a
        // request is already on its bars.
        bool heikinAshi = id?.IsHeikinAshi == true;
        bool chartTimeframe = false;
        if (answer == PineRequestAnswer.Same && heikinAshi && !answering && !options.RequestsInline)
        {
            answer = PineRequestAnswer.Higher;
            chartTimeframe = true;
            timeframe = options.TimeframePeriod;
            spec = PineSessions.ParseTimeframe(timeframe);
        }
        if (catchingUp && answer != PineRequestAnswer.Same) return Fallback;
        if (answer == PineRequestAnswer.Same)
        {
            var value = Expression(frame);
            if (answering) run.RequestRecords?.Record(key, value, run.IsConfirmed, run.BarIndex);
            return LowerTf ? Arrays(run, new List<PineValue> { value }) : value;
        }
        // A runner answering one request meets the script's other requests too; their values are
        // never read from it, so they are not worked out there.
        if (answering) return LowerTf ? Arrays(run, new List<PineValue>()) : Fallback;
        switch (answer)
        {
            case PineRequestAnswer.Higher when LowerTf && !chartTimeframe:
                if (IgnoreInvalidTimeframe is not null && PineOps.Truthy(IgnoreInvalidTimeframe(frame))) return PineValue.Na;
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security_lower_tf asked for the {timeframe} timeframe, above the chart's {options.TimeframePeriod}. " +
                    "It reads the chart's timeframe or a lower one.");
            case PineRequestAnswer.Higher:
                var feed = (run.Requests ??= new PineRequestState(run)).FeedFor(timeframe!, spec, heikinAshi);
                feed.Advance();
                var higher = feed.Value(key, lookaheadOn, gapsOn, Fallback);
                return LowerTf ? Arrays(run, new List<PineValue> { higher }) : higher;
            case PineRequestAnswer.Lower:
                if (options.LowerBars is null)
                    throw new PineRuntimeException(PineErrorCodes.ScriptError,
                        $"{Name} asked for the {timeframe} timeframe, below the chart's {options.TimeframePeriod}. " +
                        "Lower timeframes are not available here: only on a chart.");
                var lower = (run.Requests ??= new PineRequestState(run)).LowerFeedFor(timeframe!, spec, heikinAshi);
                lower.Advance();
                var values = lower.Values(key, Fallback);
                if (LowerTf) return Arrays(run, values);
                if (values.Count == 0) return Fallback;
                return lookaheadOn && run.IsHistory ? values[0] : values[^1];
            case PineRequestAnswer.OtherSymbol:
                return OtherSymbol(frame, run, key, id!, timeframe, currency, lookaheadOn, gapsOn);
            case PineRequestAnswer.OtherBars:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"{Name} asked for {BarsName(id!.Type)} bars. Of the other chart types, only Heikin Ashi is supported so far.");
            case PineRequestAnswer.OtherSession:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"{Name} asked for the {id!.Session} session. Only the chart's own session is supported so far.");
            case PineRequestAnswer.OtherAdjustment:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    Name + " asked for prices with another adjustment (" + AdjustmentWords(id!) +
                    "). Only the chart's own prices are supported so far.");
            case PineRequestAnswer.OtherCurrency:
                // The chart's own symbol in another currency is read like another symbol, converted.
                var own = id ?? (options.SymbolInfo?.TickerId is { Length: > 0 } ticker ? PineTickerId.Parse(ticker) : null);
                if (own is null)
                    throw new PineRuntimeException(PineErrorCodes.ScriptError,
                        $"{Name} asked for values in {currency}, but the chart's symbol is not known, so they cannot be converted.");
                return OtherSymbol(frame, run, key, own, timeframe, currency, lookaheadOn, gapsOn, ownSymbol: true);
            default:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"{Name} cannot use \"{timeframe}\" as a timeframe. Use one like \"60\", \"240\", \"D\", \"W\" or \"M\".");
        }
    }

    private string Name => LowerTf ? "request.security_lower_tf" : "request.security";

    // Another symbol (item 1, 2026-12-26): the host finds a venue that lists it and fetches its bars at
    // the requested timeframe (PineRuntimeOptions.SymbolBars). A runner of the script on those bars works
    // the expression out, as for the chart's own symbol at another timeframe. With currency= (part 4) the
    // bars' prices are converted first (PineCurrency), and the chart's own symbol in another currency
    // (ownSymbol) comes this way too.
    private PineValue OtherSymbol(PineFrame frame, PineRunContext run, string key, PineTickerId id, string? timeframe,
        string? currency, bool lookaheadOn, bool gapsOn, bool ownSymbol = false)
    {
        var options = run.Options;
        if (options.SymbolBars is not { } lookup)
            throw new PineRuntimeException(PineErrorCodes.ScriptError, ownSymbol
                ? $"{Name} asked for values in {currency}. Converting currencies reads rates from the venues, so it works only on a chart."
                : $"{Name} asked for {id.Symbol}, another symbol. Other symbols are read only on a chart.");
        if (id.Type is not null && !id.IsHeikinAshi)
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"{Name} asked for {BarsName(id.Type)} bars. Of the other chart types, only Heikin Ashi is supported so far.");
        string period = string.IsNullOrWhiteSpace(timeframe) ? options.TimeframePeriod : timeframe.Trim();
        var spec = PineSessions.ParseTimeframe(period);
        if (!PineRequestState.IsTimeframe(period) || spec.IsTicks || spec.Seconds <= 0)
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"{Name} cannot use \"{timeframe}\" as a timeframe. Use one like \"60\", \"240\", \"D\", \"W\" or \"M\".");
        long chartSeconds = PineSessions.ParseTimeframe(options.TimeframePeriod).Seconds;
        bool lower = spec.Seconds < chartSeconds;
        if (LowerTf && spec.Seconds > chartSeconds)
        {
            if (IgnoreInvalidTimeframe is not null && PineOps.Truthy(IgnoreInvalidTimeframe(frame))) return PineValue.Na;
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"request.security_lower_tf asked for the {timeframe} timeframe, above the chart's {options.TimeframePeriod}. " +
                "It reads the chart's timeframe or a lower one.");
        }

        var answer = lookup(id.Symbol, period);
        if (answer.Status == PineSymbolStatus.NotListed)
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"{Name} asked for {id.Symbol}. " + (answer.Message ?? "No connected venue lists it."));
        if (answer.Status == PineSymbolStatus.Pending)
        {
            (run.MissingSymbols ??= new HashSet<string>(StringComparer.Ordinal)).Add(id.Symbol);
            return LowerTf ? Arrays(run, new List<PineValue>()) : Fallback;
        }

        if (!ownSymbol) RecordRead(run, id.Symbol, answer);
        var info = answer.Info ?? PineRequestState.InfoFor(id.Symbol);
        bool aroundTheClock = PineSessions.DefaultSessionString(options with { SymbolInfo = info }) == "0000-0000:1234567";
        if (id.Session is not null && !aroundTheClock)
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"{Name} asked for the {id.Session} session. Only the venue's own session is supported so far.");
        if (!aroundTheClock &&
            (id.Adjustment is not null and not "splits" || id.Backadjustment is not null || id.SettlementAsClose is not null))
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                Name + " asked for prices with another adjustment (" + AdjustmentWords(id) +
                "). Only the venue's own prices are supported so far.");
        string to = "";
        if (!string.IsNullOrWhiteSpace(currency) && !string.Equals(currency, "NONE", StringComparison.Ordinal) &&
            !string.Equals(currency, info.Currency, StringComparison.OrdinalIgnoreCase))
        {
            to = currency.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(info.Currency))
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"{Name} asked for {id.Symbol} in {to}, but its own currency is not known, so it cannot be converted.");
            var pair = PineCurrency.Find(run, lookup, info.Currency, to);
            if (pair.Status == PineSymbolStatus.Pending) return LowerTf ? Arrays(run, new List<PineValue>()) : Fallback;
            if (pair.Status == PineSymbolStatus.NotListed)
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"{Name} asked for {id.Symbol} in {to}. " + PineCurrency.NotListedReason(info.Currency, to));
            // The runner on the converted bars answers in the new currency, so its own request matches.
            info = info with { Currency = to };
        }

        var state = run.Requests ??= new PineRequestState(run);
        if (lower)
        {
            var feed = state.SymbolLowerFeedFor(id.Symbol, period, spec, id.IsHeikinAshi, info, to);
            feed.Advance();
            var values = feed.Values(key, Fallback);
            if (LowerTf) return Arrays(run, values);
            if (values.Count == 0) return Fallback;
            return lookaheadOn && run.IsHistory ? values[0] : values[^1];
        }
        var symbolFeed = state.SymbolFeedFor(id.Symbol, period, spec, id.IsHeikinAshi, info, to);
        symbolFeed.Advance();
        var value = symbolFeed.Value(key, lookaheadOn, gapsOn, Fallback);
        return LowerTf ? Arrays(run, new List<PineValue> { value }) : value;
    }

    // The trial run reads the chart's own bars for every request; it notes what each asked for, for the
    // Check to name (item 1 part 6).
    private static void NoteForCheck(PineRunContext run, PineTickerId? id, PineRequestAnswer answer, string? currency)
    {
        string? from = null;
        if (answer == PineRequestAnswer.OtherSymbol && id is not null)
        {
            // The trial run's syminfo is na, so a ticker built from it ("BINANCE:" + na) has no ticker:
            // that is the chart's own symbol.
            string ticker = id.Symbol[(id.Symbol.IndexOf(':') + 1)..];
            if (!ticker.Any(char.IsLetterOrDigit)) return;
            var symbols = run.RequestedSymbols ??= new List<string>();
            if (!symbols.Contains(id.Symbol)) symbols.Add(id.Symbol);
            from = PineRequestState.InfoFor(id.Symbol).Currency;
        }
        else if (answer != PineRequestAnswer.OtherCurrency) return;
        if (string.IsNullOrWhiteSpace(currency) || string.Equals(currency, "NONE", StringComparison.Ordinal)) return;
        if (from is not null && PineCurrency.Same(from, currency)) return;
        PineCurrency.Note(run, from, currency);
    }

    // Which venue answered for a symbol, once per symbol and venue, for the host to say.
    internal static void RecordRead(PineRunContext run, string requested, PineSymbolAnswer answer)
    {
        if (answer.Venue is not { } venue) return;
        var reads = run.SymbolReads ??= new List<PineSymbolRead>();
        if (!reads.Exists(r => r.Requested == requested && r.Venue == venue))
            reads.Add(new PineSymbolRead(requested, venue, answer.VenueSymbol ?? requested));
    }

    // request.security_lower_tf's result: an array of the values, or for a tuple one array per item.
    private PineValue Arrays(PineRunContext run, List<PineValue> values)
    {
        int max = run.Options.MaxCollectionElements;
        if (Fallback.Reference is not PineValue[] items)
            return PineValue.ReferenceValue(new PineArray(values, max));
        var arrays = new PineValue[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var column = new List<PineValue>(values.Count);
            foreach (var value in values)
                column.Add(value.Reference is PineValue[] tuple && i < tuple.Length ? tuple[i] : items[i]);
            arrays[i] = PineValue.ReferenceValue(new PineArray(column, max));
        }
        return PineValue.ReferenceValue(arrays);
    }

    private static string BarsName(string? type) => type switch
    {
        "renko" => "Renko",
        "kagi" => "Kagi",
        "linebreak" => "Line Break",
        "pointfigure" => "Point and Figure",
        _ => type ?? "other",
    };

    private static string AdjustmentWords(PineTickerId id)
    {
        var words = new List<string>();
        if (id.Adjustment is { } adjustment)
            words.Add(adjustment == "none" ? "no adjustment" : "adjusted for " + adjustment);
        if (id.Backadjustment is not null) words.Add("back-adjusted");
        if (id.SettlementAsClose is { } settle) words.Add(settle ? "settlement as close" : "no settlement as close");
        return string.Join(", ", words);
    }
}

internal enum PineRequestAnswer
{
    Same,
    Higher,
    Lower,
    OtherSymbol,
    OtherCurrency,
    BadTimeframe,
    OtherBars,
    OtherSession,
    OtherAdjustment,
}

// The chart runner's feeds, one per higher timeframe asked for.
internal sealed class PineRequestState
{
    private readonly PineRunContext _chart;
    private readonly Dictionary<(int, string, bool), PineRequestFeed> _feeds = new();
    private readonly Dictionary<(int, string, bool), PineLowerFeed> _lowerFeeds = new();

    public PineRequestState(PineRunContext chart) => _chart = chart;

    // Every runner answering this chart's requests, for PineMemory.
    public IEnumerable<PineRunner> Runners()
    {
        foreach (var feed in _feeds.Values) yield return feed.Runner;
        foreach (var feed in _lowerFeeds.Values) yield return feed.Runner;
        foreach (var feed in _symbolFeeds.Values) yield return feed.Runner;
        foreach (var feed in _symbolLowerFeeds.Values) yield return feed.Runner;
    }

    public PineRequestFeed FeedFor(string timeframe, PineTimeframeSpec spec, bool heikinAshi = false)
    {
        var key = (spec.Multiplier, spec.Unit, heikinAshi);
        if (!_feeds.TryGetValue(key, out var feed))
        {
            feed = new PineRequestFeed(_chart, timeframe.Trim(), spec, heikinAshi);
            _feeds[key] = feed;
        }
        return feed;
    }

    public PineLowerFeed LowerFeedFor(string timeframe, PineTimeframeSpec spec, bool heikinAshi)
    {
        var key = (spec.Multiplier, spec.Unit, heikinAshi);
        if (!_lowerFeeds.TryGetValue(key, out var feed))
        {
            string tf = timeframe.Trim();
            var chart = _chart;
            feed = new PineLowerFeed(_chart, tf, spec, heikinAshi, () => chart.Options.LowerBars?.Invoke(tf), null,
                () => (chart.MissingTimeframes ??= new HashSet<string>(StringComparer.Ordinal)).Add(tf));
            _lowerFeeds[key] = feed;
        }
        return feed;
    }

    // Another symbol's feeds, by the symbol as written, the timeframe and Heikin Ashi.
    private readonly Dictionary<(string, int, string, bool, string), PineSymbolFeed> _symbolFeeds = new();
    private readonly Dictionary<(string, int, string, bool, string), PineLowerFeed> _symbolLowerFeeds = new();
    // Converted bars by symbol, timeframe and currency, with what they were made from: the two lists, and
    // their counts and last bars, as a forming bar changes in place.
    private readonly Dictionary<(string, string, string), (Made Made, List<PineBar> Bars)> _converted = new();

    private readonly record struct Made(IReadOnlyList<PineBar> Source, int SourceCount, PineBar SourceLast,
        IReadOnlyList<PineBar> Daily, int DailyCount, PineBar DailyLast)
    {
        public static Made Of(IReadOnlyList<PineBar> source, IReadOnlyList<PineBar> daily) => new(
            source, source.Count, source.Count > 0 ? source[^1] : default,
            daily, daily.Count, daily.Count > 0 ? daily[^1] : default);
    }

    // to: the currency to convert prices into, or "" for none.
    public PineSymbolFeed SymbolFeedFor(string symbol, string timeframe, PineTimeframeSpec spec, bool heikinAshi,
        PineSymbolInfo info, string to = "")
    {
        var key = (symbol, spec.Multiplier, spec.Unit, heikinAshi, to);
        if (!_symbolFeeds.TryGetValue(key, out var feed))
        {
            feed = new PineSymbolFeed(_chart, symbol, timeframe, spec, heikinAshi, info, () => SymbolBars(symbol, timeframe, to));
            _symbolFeeds[key] = feed;
        }
        return feed;
    }

    public PineLowerFeed SymbolLowerFeedFor(string symbol, string timeframe, PineTimeframeSpec spec, bool heikinAshi,
        PineSymbolInfo info, string to = "")
    {
        var key = (symbol, spec.Multiplier, spec.Unit, heikinAshi, to);
        if (!_symbolLowerFeeds.TryGetValue(key, out var feed))
        {
            var chart = _chart;
            feed = new PineLowerFeed(_chart, timeframe, spec, heikinAshi, () => SymbolBars(symbol, timeframe, to), info,
                () => (chart.MissingSymbols ??= new HashSet<string>(StringComparer.Ordinal)).Add(symbol));
            _symbolLowerFeeds[key] = feed;
        }
        return feed;
    }

    // Another symbol's bars, in another currency when `to` is given; null while any of it is on its way.
    private IReadOnlyList<PineBar>? SymbolBars(string symbol, string timeframe, string to)
    {
        var source = PineSymbolFeed.Bars(_chart, symbol, timeframe);
        if (source is null || to.Length == 0) return source;
        var answer = _chart.Options.SymbolBars!(symbol, timeframe);
        string? from = (answer.Info ?? InfoFor(symbol)).Currency;
        if (string.IsNullOrWhiteSpace(from)) return null;
        var pair = PineCurrency.Find(_chart, _chart.Options.SymbolBars!, from, to);
        if (!pair.Found) return null;
        var key = (symbol, timeframe, to);
        var now = Made.Of(source, pair.Daily);
        if (_converted.TryGetValue(key, out var cached) && cached.Made == now) return cached.Bars;
        var bars = PineCurrency.Convert(source, pair);
        _converted[key] = (now, bars);
        return bars;
    }

    // syminfo on another symbol when the host says nothing more: its name, prefix and pair.
    internal static PineSymbolInfo InfoFor(string symbol)
    {
        int colon = symbol.IndexOf(':');
        string ticker = colon >= 0 ? symbol[(colon + 1)..] : symbol;
        var pair = Services.Trading.SymbolAssets.Split(ticker);
        return new PineSymbolInfo
        {
            TickerId = symbol,
            Prefix = colon > 0 ? symbol[..colon] : null,
            Ticker = ticker,
            Currency = pair.Recognised ? pair.Quote : null,
            BaseCurrency = pair.Recognised ? pair.Base : null,
        };
    }

    internal static bool IsTimeframe(string text) => LooksLikeTimeframe(text);

    public static PineRequestAnswer Classify(PineRuntimeOptions options, PineTickerId? id, string? timeframe,
        string? currency, out PineTimeframeSpec spec)
    {
        spec = default;
        if (!SameSymbol(options, id?.Symbol)) return PineRequestAnswer.OtherSymbol;
        if (id is not null && id.Type is not null && !id.IsHeikinAshi) return PineRequestAnswer.OtherBars;
        // Sessions and adjustments change nothing on a market that trades around the clock with no
        // splits or dividends (crypto). Elsewhere the terminal has only the chart's own bars.
        bool aroundTheClock = PineSessions.DefaultSessionString(options) == "0000-0000:1234567";
        if (id?.Session is not null && !aroundTheClock) return PineRequestAnswer.OtherSession;
        if (id is not null && !aroundTheClock &&
            (id.Adjustment is not null and not "splits" || id.Backadjustment is not null || id.SettlementAsClose is not null))
            return PineRequestAnswer.OtherAdjustment;
        // currency.NONE ("NONE") is TradingView's "no conversion".
        if (!string.IsNullOrWhiteSpace(currency) && !string.Equals(currency, "NONE", StringComparison.Ordinal) &&
            !string.Equals(currency, options.SymbolInfo?.Currency, StringComparison.OrdinalIgnoreCase))
            return PineRequestAnswer.OtherCurrency;
        if (string.IsNullOrWhiteSpace(timeframe)) return PineRequestAnswer.Same;
        if (!LooksLikeTimeframe(timeframe)) return PineRequestAnswer.BadTimeframe;
        spec = PineSessions.ParseTimeframe(timeframe);
        if (spec.IsTicks || spec.Seconds <= 0) return PineRequestAnswer.BadTimeframe;
        long chart = PineSessions.ParseTimeframe(options.TimeframePeriod).Seconds;
        if (spec.Seconds == chart) return PineRequestAnswer.Same;
        return spec.Seconds > chart ? PineRequestAnswer.Higher : PineRequestAnswer.Lower;
    }

    private static bool LooksLikeTimeframe(string text)
    {
        text = text.Trim();
        int i = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i])) i++;
        if (i == text.Length) return i > 0;
        return i == text.Length - 1 && "SDWMsdwm".Contains(text[i]);
    }

    // The chart's own symbol under any of its names. With no symbol known, syminfo.tickerid is na,
    // and a na or empty symbol is taken to mean the chart's. The exchange prefix and the
    // separators in a pair ("BTC/USDT") are not compared, as the terminal's symbols carry none.
    private static bool SameSymbol(PineRuntimeOptions options, string? symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol)) return true;
        int colon = symbol.IndexOf(':');
        if (colon > 0 && options.NamesOtherVenue?.Invoke(symbol[..colon].Trim()) == true) return false;
        var info = options.SymbolInfo;
        if (info is null) return false;
        string wanted = Bare(symbol);
        foreach (string? name in new[] { info.TickerId, info.MainTickerId, info.Ticker })
        {
            if (!string.IsNullOrWhiteSpace(name) &&
                string.Equals(Bare(name), wanted, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string Bare(string symbol)
    {
        int colon = symbol.LastIndexOf(':');
        string tail = colon >= 0 ? symbol[(colon + 1)..] : symbol;
        return new string(tail.Where(c => c is not ('/' or '-' or '_' or ' ')).ToArray());
    }
}

// What a runner answering request.security worked out at each call, by the call's key: one value per
// finished higher-timeframe bar, and the value on the forming bar from its latest run.
internal sealed class PineRequestRecords
{
    private readonly Dictionary<string, List<PineValue>> _closed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PineValue> _forming = new(StringComparer.Ordinal);

    public void BeginRun() => _forming.Clear();

    public void Record(string key, PineValue value, bool confirmed, int barIndex)
    {
        if (!confirmed)
        {
            _forming[key] = value;
            return;
        }
        if (!_closed.TryGetValue(key, out var list))
        {
            list = new List<PineValue>();
            _closed[key] = list;
        }
        while (list.Count < barIndex) list.Add(PineValue.Missing);
        if (list.Count == barIndex) list.Add(value);
        else list[barIndex] = value;
    }

    public PineValue Closed(string key, int index, PineValue fallback)
    {
        if (index < 0 || !_closed.TryGetValue(key, out var list) || index >= list.Count) return fallback;
        var value = list[index];
        return value.IsMissing ? fallback : value;
    }

    public PineValue Forming(string key, PineValue fallback) =>
        _forming.TryGetValue(key, out var value) ? value : fallback;
}

// One higher timeframe: its runner, and the higher-timeframe bar being built from the chart's bars.
// For Heikin Ashi (at that timeframe or the chart's own) each built bar is turned into its Heikin Ashi
// bar before the runner sees it, as TradingView builds them from that timeframe's own bars.
internal sealed class PineRequestFeed
{
    private sealed class OpenBar
    {
        public required long Key { get; init; }
        public required PineBar Bar { get; set; }
        public required int FirstChartIndex { get; init; }
        public required int LastChartIndex { get; set; }
    }

    private readonly PineRunContext _chart;
    private readonly PineRunner _runner;
    private readonly string _timeframe;
    private readonly PineTimeBuckets _buckets;
    private readonly List<int> _firstChartIndex = new();
    private readonly List<int> _lastChartIndex = new();
    private long _advancedFor = -1;
    private int _fed;
    private OpenBar? _open;
    private int _formedAtFed = -1;
    private readonly PineHeikinAshi? _heikinAshi;
    private readonly PineTimeframeSpec _spec;
    private bool _warmedUp;
    // The venue's bar for the period the chart starts in, when the chart starts part way through it.
    private PineBar? _seed;
    private long _seedKey;

    public PineRequestFeed(PineRunContext chart, string timeframe, PineTimeframeSpec spec, bool heikinAshi = false)
    {
        _chart = chart;
        _heikinAshi = heikinAshi ? new PineHeikinAshi() : null;
        _timeframe = timeframe;
        _spec = spec;
        _buckets = new PineTimeBuckets(chart.Options, spec);
        _runner = AnsweringRunner(chart, timeframe, spec);
    }

    // A runner of the chart's script at another timeframe, answering its request.security calls there;
    // with info, on another symbol's bars.
    internal static PineRunner AnsweringRunner(PineRunContext chart, string timeframe, PineTimeframeSpec spec,
        PineSymbolInfo? info = null)
    {
        var requestOptions = chart.Options with
        {
            SymbolInfo = info ?? chart.Options.SymbolInfo,
            // A runner for another symbol answers that symbol under the prefix the script gave it, so the
            // chart's venue says nothing about which prefixes are its own.
            NamesOtherVenue = info is null ? chart.Options.NamesOtherVenue : null,
            TimeframePeriod = timeframe,
            TimeframeMultiplier = spec.Multiplier,
            Request = new PineRequestTarget(timeframe),
            RequestsInline = false,
        };
        var runner = PineRunner.Create(chart.Runner.Bound, requestOptions);
        if (runner.Context is { } context) context.StrategyContext = chart.StrategyContext;
        return runner;
    }

    internal PineRunner Runner => _runner;

    // Brings the higher-timeframe runner up to the chart's current run, once per run.
    public void Advance()
    {
        if (_advancedFor == _chart.ExecutionId) return;
        _advancedFor = _chart.ExecutionId;
        var current = _chart.CurrentBar;
        long currentKey = _buckets.Key(current.Time);
        if (!_warmedUp) WarmUp(ChartBarAt(0));
        if (_chart.HistoryBars is { } history)
        {
            // History: take in every bar of the current higher-timeframe bar, reading ahead.
            int known = _chart.HistoryOffset + history.Count;
            while (_fed < known)
            {
                var bar = HistoryBarAt(history, _fed);
                long key = _buckets.Key(bar.Time);
                if (_fed > _chart.BarIndex && key != currentKey) break;
                Take(bar, key, _fed, history: true);
                _fed++;
            }
            if (_open is not null)
            {
                if (_fed < known) Close(history: true);
                else if (_formedAtFed != _fed)
                {
                    Form(Complete(_open));
                    _formedAtFed = _fed;
                }
            }
            return;
        }

        // Live: take in the chart's closed bars, then run the forming higher-timeframe bar.
        var closed = _chart.Runner.CommittedBars;
        while (_fed < closed.Count)
        {
            var bar = closed[_fed];
            Take(bar, _buckets.Key(bar.Time), _fed, history: false);
            _fed++;
        }
        if (_open is not null && _open.Key != currentKey) Close(history: false);
        var forming = _open is null ? Start(current, currentKey) : Merge(_open.Bar, current);
        Form(forming);
        _formedAtFed = -1;
    }

    public PineValue Value(string key, bool lookaheadOn, bool gapsOn, PineValue fallback)
    {
        var records = _runner.Context?.RequestRecords;
        if (records is null) return fallback;
        int closedCount = _runner.CommittedBars.Count;
        int chartIndex = _chart.BarIndex;
        if (_chart.HistoryBars is not null)
        {
            if (_open is null)
            {
                int h = closedCount - 1;
                if (h < 0) return fallback;
                if (lookaheadOn)
                    return gapsOn && chartIndex != _firstChartIndex[h] ? fallback : records.Closed(key, h, fallback);
                if (chartIndex == _lastChartIndex[h]) return records.Closed(key, h, fallback);
                return gapsOn && !WarmedBarAtFirstChartBar(h - 1, chartIndex) ? fallback : records.Closed(key, h - 1, fallback);
            }
            if (lookaheadOn)
                return gapsOn && chartIndex != _open.FirstChartIndex ? fallback : records.Forming(key, fallback);
            return gapsOn && !WarmedBarAtFirstChartBar(closedCount - 1, chartIndex)
                ? fallback : records.Closed(key, closedCount - 1, fallback);
        }
        // Live: the forming higher-timeframe bar. With gaps on, only the chart bar that closes it has a value.
        if (gapsOn && !(_chart.IsConfirmed && _buckets.Finishes(_chart.CurrentBar, _buckets.Key(_chart.CurrentBar.Time))))
            return fallback;
        return records.Forming(key, fallback);
    }

    // With gaps on, a bar closed before the chart began has no chart bar of its own to close on: as on
    // TradingView, its value shows on the chart's first bar.
    private bool WarmedBarAtFirstChartBar(int h, int chartIndex) =>
        chartIndex == 0 && h >= 0 && _lastChartIndex[h] < 0;

    private PineBar HistoryBarAt(IReadOnlyList<PineBar> history, int index) =>
        index < _chart.HistoryOffset ? _chart.Runner.CommittedBars[index] : history[index - _chart.HistoryOffset];

    private PineBar ChartBarAt(int index)
    {
        if (_chart.HistoryBars is { } history) return HistoryBarAt(history, index);
        var closed = _chart.Runner.CommittedBars;
        return index < closed.Count ? closed[index] : _chart.CurrentBar;
    }

    // Daily and longer timeframes reach back before the chart's first bar, as on TradingView: the host's
    // bars for the periods before the one the chart starts in are run first. Intraday ones start with
    // the chart, on TradingView too.
    private void WarmUp(PineBar first)
    {
        _warmedUp = true;
        if (_spec.IsIntraday || _chart.Options.HigherBars?.Invoke(_timeframe) is not { Count: > 0 } bars) return;
        long firstKey = _buckets.Key(first.Time);
        PineBar? pending = null;
        long pendingKey = 0;
        int i = 0;
        for (; i < bars.Count; i++)
        {
            var bar = bars[i];
            long key = _buckets.Key(bar.Time);
            if (key >= firstKey) break;
            if (pending is { } done && key != pendingKey) RunWarm(done);
            pending = pending is { } open && key == pendingKey ? Merge(open, bar) : Start(bar, key);
            pendingKey = key;
        }
        if (pending is { } last) RunWarm(last);
        // The period the chart starts in: the host's bar for it, when the chart misses its beginning
        // and the bar has closed (a later bar follows it).
        PineBar? seed = null;
        for (; i < bars.Count && _buckets.Key(bars[i].Time) == firstKey; i++)
            seed = seed is { } open ? Merge(open, bars[i]) : bars[i];
        if (seed is { } s && i < bars.Count && s.Time < first.Time)
        {
            _seed = s;
            _seedKey = firstKey;
        }
    }

    private void RunWarm(PineBar bar)
    {
        _runner.RunRequestedHistoryBar(_heikinAshi?.Close(bar) ?? bar);
        ThrowIfFailed();
        _firstChartIndex.Add(-1);
        _lastChartIndex.Add(-1);
    }

    // The bar the chart built for a period, with what it missed of the period it starts in.
    private PineBar Complete(OpenBar open)
    {
        if (_seed is not { } seed || open.Key != _seedKey) return open.Bar;
        var bar = open.Bar;
        return bar with
        {
            Time = Start(seed, open.Key).Time,
            Open = seed.Open,
            High = Max(seed.High, bar.High),
            Low = Min(seed.Low, bar.Low),
            Volume = double.IsNaN(seed.Volume) ? bar.Volume : seed.Volume,
        };
    }

    private void Take(PineBar bar, long key, int chartIndex, bool history)
    {
        if (_open is not null && _open.Key != key) Close(history);
        if (_open is null)
        {
            _open = new OpenBar
            {
                Key = key,
                Bar = Start(bar, key),
                FirstChartIndex = chartIndex,
                LastChartIndex = chartIndex,
            };
        }
        else
        {
            _open.Bar = Merge(_open.Bar, bar);
            _open.LastChartIndex = chartIndex;
        }
        if (_buckets.Finishes(bar, key)) Close(history);
    }

    private void Close(bool history)
    {
        var open = _open!;
        _open = null;
        _formedAtFed = -1;
        var bar = Complete(open);
        bar = _heikinAshi?.Close(bar) ?? bar;
        if (history && !_runner.HasFormingBar) _runner.RunRequestedHistoryBar(bar);
        else _runner.CloseBar(bar);
        ThrowIfFailed();
        _firstChartIndex.Add(open.FirstChartIndex);
        _lastChartIndex.Add(open.LastChartIndex);
    }

    private void Form(PineBar bar)
    {
        _runner.UpdateForming(_heikinAshi?.Form(bar) ?? bar);
        ThrowIfFailed();
    }

    private void ThrowIfFailed()
    {
        if (_runner.Error is not { } error) return;
        throw new PineRuntimeException(error.Code,
            $"{error.Message} (while working out request.security at the {_timeframe} timeframe)");
    }

    private PineBar Start(PineBar bar, long key) => bar with { Time = _buckets.Time(bar.Time, key) };

    private static PineBar Merge(PineBar open, PineBar bar) => open with
    {
        High = Max(open.High, bar.High),
        Low = Min(open.Low, bar.Low),
        Close = bar.Close,
        Volume = double.IsNaN(open.Volume) ? bar.Volume : double.IsNaN(bar.Volume) ? open.Volume : open.Volume + bar.Volume,
    };

    private static double Max(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);
    private static double Min(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);
}

// The bars of one timeframe, as TradingView counts them, for building that timeframe's bars out of
// shorter ones.
internal sealed class PineTimeBuckets
{
    private readonly PineTimeframeSpec _spec;
    private readonly long _chartPeriodMs;
    private readonly string _session;
    private readonly string _zone;

    public PineTimeBuckets(PineRuntimeOptions chart, PineTimeframeSpec spec)
    {
        _spec = spec;
        _chartPeriodMs = PineSessions.InSeconds(chart.TimeframePeriod) * 1000L;
        _session = PineSessions.DefaultSessionString(chart);
        _zone = PineTimeZones.EffectiveTimeZone(chart);
    }

    // Which bar of the timeframe a bar opening at this time belongs to. Intraday bars are counted
    // from the session's start each day; days, weeks and months from the trading day's date.
    public long Key(long time)
    {
        if (_spec.IsIntraday)
        {
            long dayStart = DayStart(time);
            long ms = _spec.Seconds * 1000L;
            return dayStart + Math.Max(0, time - dayStart) / ms * ms;
        }
        long day = TradingDay(time);
        int n = Math.Max(1, _spec.Multiplier);
        if (_spec.IsDaily) return FloorBy(day, n);
        if (_spec.IsWeekly)
        {
            // 1970-01-05 was a Monday: weeks are counted from it.
            long monday = day - (((day - 4) % 7) + 7) % 7;
            return 4 + FloorBy((monday - 4) / 7, n) * 7;
        }
        var date = DateTime.UnixEpoch.AddDays(day);
        return FloorBy(date.Year * 12L + date.Month - 1, n);
    }

    // The higher-timeframe bar's own time: the start of its slot for intraday, else the session start
    // of the first trading day it holds. A daily or longer chart bar already opens at that session start,
    // so its own time is used: a stock's month then opens at 09:30, as TradingView stamps it.
    public long Time(long time, long key) =>
        _spec.IsIntraday ? key : _chartPeriodMs >= 86_400_000 ? time : DayStart(time);

    public bool Finishes(PineBar bar, long key)
    {
        if (_chartPeriodMs <= 0) return false;
        long end = End(bar.Time, key);
        return end != long.MaxValue && bar.Time + _chartPeriodMs >= end;
    }

    // When the higher-timeframe bar ends, so the chart bar reaching it is known to be its last. Unknown
    // (the bar then closes when the next one starts) for several days at a time.
    private long End(long time, long key)
    {
        if (_spec.IsIntraday)
            return Math.Min(key + _spec.Seconds * 1000L, PineSessions.SessionEndMs(time, _session, _zone));
        if (_spec.IsDaily)
            return _spec.Multiplier <= 1 ? PineSessions.SessionEndMs(time, _session, _zone) : long.MaxValue;
        var zone = PineTimeZones.FindZone(_zone);
        DateTime next;
        if (_spec.IsWeekly)
            next = DateTime.UnixEpoch.AddDays(key + 7L * Math.Max(1, _spec.Multiplier));
        else
        {
            long month = key + Math.Max(1, _spec.Multiplier);
            next = new DateTime((int)(month / 12), (int)(month % 12) + 1, 1);
        }
        return PineTimeZones.LocalToUtcMs(DateTime.SpecifyKind(next, DateTimeKind.Unspecified), zone);
    }

    private long DayStart(long time)
    {
        var (start, _) = PineSessions.SessionBounds(time, _session, _zone);
        var zone = PineTimeZones.FindZone(_zone);
        if (start == DateTime.MinValue) start = PineTimeZones.ToLocal(time, _zone).Date;
        return PineTimeZones.LocalToUtcMs(start, zone);
    }

    private long TradingDay(long time) =>
        (long)Math.Floor(PineSessions.TradingDayMs(time, _session, _zone) / 86_400_000.0);

    private static long FloorBy(long value, long n) => value >= 0 ? value / n * n : -((-value + n - 1) / n) * n;
}

// TradingView's Heikin Ashi: close is the bar's average price, open the midpoint of the previous
// Heikin Ashi bar's open and close ((open + close) / 2 on the first bar), high and low take them in.
internal sealed class PineHeikinAshi
{
    // The last finished Heikin Ashi bar's open and close, which the next one's open is made from.
    private double _open = double.NaN;
    private double _close = double.NaN;

    // A finished bar: the next bar's open is made from it.
    public PineBar Close(PineBar bar)
    {
        var ha = Form(bar);
        (_open, _close) = (ha.Open, ha.Close);
        return ha;
    }

    // A forming bar: nothing is kept.
    public PineBar Form(PineBar bar)
    {
        double close = (bar.Open + bar.High + bar.Low + bar.Close) / 4;
        double open = double.IsNaN(_open) || double.IsNaN(_close) ? (bar.Open + bar.Close) / 2 : (_open + _close) / 2;
        return bar with
        {
            Open = open,
            High = Max(bar.High, Math.Max(open, close)),
            Low = Min(bar.Low, Math.Min(open, close)),
            Close = close,
        };
    }

    private static double Max(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);
    private static double Min(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);
}
