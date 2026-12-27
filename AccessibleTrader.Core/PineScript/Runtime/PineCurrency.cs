namespace AccessibleTrader.Core.PineScript.Runtime;

// Converting between currencies (item 1 parts 4 and 5, 2026-12-26), for request.security's currency=
// and request.currency_rate. The rate comes from a pair's daily bars, read like any other symbol
// (PineRuntimeOptions.SymbolBars), so the venue order is the host's and the venue that answered is said:
// the pair written from-then-to ("USDTUSD"), then to-then-from with its rate turned over ("USDUSDT"),
// each in the chart's market and then as a forex pair ("FX:EURUSD"). A bar's rate is the close of the
// last daily bar finished before the bar opens, as the reference says TradingView converts at "the
// previous daily value" of the pair. Not compared with TradingView's numbers: its pairs come from other
// sources than the terminal's venues.
internal static class PineCurrency
{
    private const long DayMs = 86_400_000L;

    // A pair found (its daily bars, and whether the rate is the close turned over), still being looked
    // for, or listed nowhere.
    internal readonly record struct Pair(PineSymbolStatus Status, IReadOnlyList<PineBar> Daily, bool Inverted, string Wanted)
    {
        public bool Found => Status == PineSymbolStatus.Found;
    }

    public static bool Same(string from, string to) =>
        string.Equals(from.Trim(), to.Trim(), StringComparison.OrdinalIgnoreCase);

    // Asks the host for the pair, in order, stopping at the first that is found or still being looked for.
    public static Pair Find(PineRunContext run, Func<string, string, PineSymbolAnswer> lookup, string from, string to)
    {
        string f = from.Trim().ToUpperInvariant(), t = to.Trim().ToUpperInvariant();
        string wanted = f + t;
        foreach (var (symbol, inverted) in new[] { (f + t, false), (t + f, true), ("FX:" + f + t, false), ("FX:" + t + f, true) })
        {
            var answer = lookup(symbol, "D");
            if (answer.Status == PineSymbolStatus.NotListed) continue;
            if (answer.Status == PineSymbolStatus.Pending)
            {
                (run.MissingSymbols ??= new HashSet<string>(StringComparer.Ordinal)).Add(symbol);
                return new Pair(PineSymbolStatus.Pending, Array.Empty<PineBar>(), inverted, wanted);
            }
            PineRequestSite.RecordRead(run, symbol, answer);
            return new Pair(PineSymbolStatus.Found, answer.Bars ?? Array.Empty<PineBar>(), inverted, wanted);
        }
        return new Pair(PineSymbolStatus.NotListed, Array.Empty<PineBar>(), false, wanted);
    }

    // The rate at a time: the close of the last daily bar finished by then, or na before the first.
    public static double Rate(Pair pair, long time)
    {
        var bars = pair.Daily;
        int lo = 0, hi = bars.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (bars[mid].Time + DayMs <= time) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        if (found < 0) return double.NaN;
        double close = bars[found].Close;
        if (!double.IsFinite(close) || close <= 0) return double.NaN;
        return pair.Inverted ? 1.0 / close : close;
    }

    // Bars in another currency: prices times the rate at each bar; volume is not money and stays.
    public static List<PineBar> Convert(IReadOnlyList<PineBar> bars, Pair pair)
    {
        var converted = new List<PineBar>(bars.Count);
        foreach (var bar in bars)
        {
            double rate = Rate(pair, bar.Time);
            converted.Add(bar with { Open = bar.Open * rate, High = bar.High * rate, Low = bar.Low * rate, Close = bar.Close * rate });
        }
        return converted;
    }

    // A conversion the trial run asked for, once each, for the Check to name.
    public static void Note(PineRunContext run, string? from, string to)
    {
        var need = new PineCurrencyNeed(from?.Trim().ToUpperInvariant(), to.Trim().ToUpperInvariant());
        var needs = run.RequestedCurrencies ??= new List<PineCurrencyNeed>();
        if (!needs.Contains(need)) needs.Add(need);
    }

    // The sentence when no venue lists a pair for the two currencies.
    public static string NotListedReason(string from, string to) =>
        $"No connected venue lists a pair for {from.Trim().ToUpperInvariant()} and {to.Trim().ToUpperInvariant()} to convert with. " +
        "Connect a venue that has one, or leave the currency out.";
}

// request.currency_rate (item 1 part 5): the rate at the current bar, from the same pairs as currency=.
// While the pair is being looked for or fetched it is na, and the chart is calculated again when it comes.
public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryCurrency()
    {
        Register("request.currency_rate", (ctx, args) =>
        {
            string? from = StringArg(ctx, args, "from", 0);
            string? to = StringArg(ctx, args, "to", 1);
            bool ignoreInvalid = BoolArg(ctx, args, "ignore_invalid_currency", 2);
            if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to)) return PineValue.Na;
            var run = ctx.Run;
            run.CountRequest("request.currency_rate", "request.currency_rate|" + from.Trim().ToUpperInvariant() + "|" + to.Trim().ToUpperInvariant());
            if (PineCurrency.Same(from, to)) return PineValue.NumberValue(1);
            // The Check's trial run has no venues: it notes the rate and goes on, so later requests are seen.
            if (run.Options.RequestsInline && run.Options.Request is null)
            {
                PineCurrency.Note(run, from, to);
                return PineValue.Na;
            }
            if (run.Options.SymbolBars is not { } lookup)
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    "request.currency_rate reads rates from the venues, so it works only on a chart.");
            var pair = PineCurrency.Find(run, lookup, from, to);
            if (pair.Status == PineSymbolStatus.Pending) return PineValue.Na;
            if (pair.Status == PineSymbolStatus.NotListed)
            {
                if (ignoreInvalid) return PineValue.Na;
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.currency_rate asked for {from.Trim().ToUpperInvariant()} to {to.Trim().ToUpperInvariant()}. " +
                    PineCurrency.NotListedReason(from, to));
            }
            return PineValue.NumberValue(PineCurrency.Rate(pair, run.CurrentBar.Time));
        });
    }
}
