namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// The chart a first visit opens on: the one place that names it. A first visit is one with no
    /// saved session or workspace, on the desktop, for a hosted guest and for a new account alike.
    /// Change these four values to change that chart. Cody's choice, 2026-12-26: Bitstamp, one day;
    /// 2026-12-27: BTC/USD, Bitstamp's busy book (its BTC/USDT book trades about 1 BTC a day, and the
    /// provider sends a "BTCUSDT" chart to the BTC/USD book anyway, so the name now says what it shows).
    /// </summary>
    public static class FirstVisitDefaults
    {
        public const string Market    = "Crypto";
        public const string Provider  = "Bitstamp";
        public const string Symbol    = "BTC/USD";
        public const string Timeframe = "1d";

        /// <summary>Said after the first-visit chart loads (accessibility lead 2026-12-26: a chart
        /// nobody chose is named, with the way to change it). The pair is said "BTC USD": the
        /// venue's own spelling runs together ("BTCUSD") and a slash is read or dropped depending
        /// on the screen reader's punctuation level.</summary>
        public static string OpenedSentence =>
            $"Opened {Symbol.Replace('/', ' ')} on {Provider}, {(Timeframe == "1d" ? "daily" : Timeframe)} chart. Press Alt+G for the Go bar to open another.";

        /// <summary>Said when the first-visit chart is not on offer and the Welcome screen stays.</summary>
        public const string NotOpenedSentence = "No chart is open. Press Alt+G for the Go bar to open one.";

        /// <summary>
        /// True while the first-visit chart loads, so its "Ready." is not said: the startup
        /// greeting names the chart instead, as one utterance (accessibility lead 2026-12-26;
        /// three assertive lines inside 23 ms left only the last one heard). Async-local, so it
        /// covers that load's own call chain and nothing another circuit is doing.
        /// </summary>
        public static bool LoadingQuietly => _quiet.Value;
        private static readonly AsyncLocal<bool> _quiet = new();

        /// <summary>Marks the current call chain as the first-visit load until disposed.</summary>
        public static IDisposable QuietLoad()
        {
            _quiet.Value = true;
            return new Unquiet();
        }

        private sealed class Unquiet : IDisposable
        {
            public void Dispose() => _quiet.Value = false;
        }

        /// <summary>The sentence the greeting opens with, or null when there is nothing to say.</summary>
        public static string? SentenceFor(FirstVisitOutcome outcome) => outcome switch
        {
            FirstVisitOutcome.Opened     => OpenedSentence,
            FirstVisitOutcome.NotOffered => NotOpenedSentence,
            _ => null,
        };

        private static string Norm(string? s) =>
            new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        /// <summary>The entry in <paramref name="symbols"/> that is <see cref="Symbol"/>, in the
        /// provider's own spelling ("BTCUSD" for "BTC/USD"; never "BTCUSDT"), or null when the provider is not
        /// <see cref="Provider"/> or the symbol is not listed. Separators are ignored.</summary>
        public static string? SymbolIn(string provider, IReadOnlyList<string> symbols)
        {
            if (!string.Equals(provider, Provider, StringComparison.OrdinalIgnoreCase)) return null;
            var n = Norm(Symbol);
            return symbols.FirstOrDefault(s => Norm(s) == n);
        }
    }

    /// <summary>What a first visit did. Said by the startup greeting, not by the orchestrator.</summary>
    public enum FirstVisitOutcome
    {
        /// <summary>Nothing to say: a chart was already open, or the load failed (the data path
        /// says that itself).</summary>
        None,
        /// <summary>The default chart opened and has bars.</summary>
        Opened,
        /// <summary>The default chart is not on offer here; the Welcome screen stays.</summary>
        NotOffered,
    }
}
