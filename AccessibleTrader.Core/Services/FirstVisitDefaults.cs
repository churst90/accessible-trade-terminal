namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// The chart a first visit opens on: the one place that names it. A first visit is one with no
    /// saved session or workspace, on the desktop, for a hosted guest and for a new account alike.
    /// Change these four values to change that chart. Cody's choice, 2026-12-26: Bitstamp, BTC/USDT,
    /// one day.
    /// </summary>
    public static class FirstVisitDefaults
    {
        public const string Market    = "Crypto";
        public const string Provider  = "Bitstamp";
        public const string Symbol    = "BTC/USDT";
        public const string Timeframe = "1d";

        /// <summary>Said after the first-visit chart loads (accessibility lead 2026-12-26: a chart
        /// nobody chose is named, with the way to change it). The pair is said "BTC USDT": the
        /// venue's own spelling runs together ("BTCUSDT") and a slash is read or dropped depending
        /// on the screen reader's punctuation level.</summary>
        public static string OpenedSentence =>
            $"Opened {Symbol.Replace('/', ' ')} on {Provider}, {(Timeframe == "1d" ? "daily" : Timeframe)} chart. Press Alt+G for the Go bar to open another.";

        /// <summary>Said when the first-visit chart is not on offer and the Welcome screen stays.</summary>
        public const string NotOpenedSentence = "No chart is open. Press Alt+G for the Go bar to open one.";

        private static string Norm(string? s) =>
            new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        /// <summary>The entry in <paramref name="symbols"/> that is <see cref="Symbol"/>, in the
        /// provider's own spelling ("BTCUSDT" for "BTC/USDT"), or null when the provider is not
        /// <see cref="Provider"/> or the symbol is not listed. Separators are ignored.</summary>
        public static string? SymbolIn(string provider, IReadOnlyList<string> symbols)
        {
            if (!string.Equals(provider, Provider, StringComparison.OrdinalIgnoreCase)) return null;
            var n = Norm(Symbol);
            return symbols.FirstOrDefault(s => Norm(s) == n);
        }
    }
}
