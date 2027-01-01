namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>
    /// The words a ShareDocument v1 may use for a kind, a style or a type, and the caps it keeps.
    /// A reader refuses a word that is not listed. Adding a word is a change to the format, so it
    /// goes here and nowhere else.
    /// </summary>
    public static class ShareWords
    {
        public const string FormatName = "accessibletrader.share";
        public const int CurrentVersion = 1;

        // ── Caps ────────────────────────────────────────────────────────────────────
        /// <summary>The largest document, in UTF-8 bytes.</summary>
        public const int MaxBytes = 8 * 1024 * 1024;
        /// <summary>The deepest JSON nesting.</summary>
        public const int MaxDepth = 16;
        public const int MaxBars = 5000;
        public const int MaxSeries = 64;
        public const int MaxOutputsPerSeries = 16;
        public const int MaxLevelsPerSeries = 16;
        public const int MaxDrawings = 200;
        public const int MaxPointsPerDrawing = 6;
        public const int MaxPanes = 64;
        /// <summary>The longest free text (a drawing's label).</summary>
        public const int MaxText = 500;
        /// <summary>The longest owner name.</summary>
        public const int MaxOwnerName = 30;
        /// <summary>The longest series or output name.</summary>
        public const int MaxLabel = 100;
        /// <summary>The longest market, provider, symbol, timeframe or version text.</summary>
        public const int MaxKey = 64;

        // ── Sources ─────────────────────────────────────────────────────────────────
        public const string SourceDesktop = "desktop";
        public const string SourceWebsite = "website";
        public static readonly IReadOnlySet<string> SourceKinds = Set(SourceDesktop, SourceWebsite);

        // ── Chart types, scales ─────────────────────────────────────────────────────
        public const string ChartCandles = "candles";
        public static readonly IReadOnlySet<string> BrickChartTypes =
            Set("renko", "rangebars", "linebreak", "kagi", "pointandfigure");
        public static readonly IReadOnlySet<string> ChartTypes = Set(
            "candles", "line", "area", "bars", "hollowcandles", "baseline", "highlow", "hlcarea",
            "volumecandles", "renko", "rangebars", "linebreak", "kagi", "pointandfigure");

        public const string ScaleRegular = "regular";
        public static readonly IReadOnlySet<string> ScaleModes = Set("regular", "percent", "indexed");

        // ── Series ──────────────────────────────────────────────────────────────────
        public const string KindBuiltIn = "builtin";
        public const string KindCustom = "custom";
        public const string KindMyData = "mydata";
        public static readonly IReadOnlySet<string> SeriesKinds = Set(KindBuiltIn, KindCustom, KindMyData);

        public const string StyleLine = "line";
        public static readonly IReadOnlySet<string> OutputStyles = Set("line", "histogram", "area", "step", "markers");

        // ── Drawings ────────────────────────────────────────────────────────────────
        public static readonly IReadOnlySet<string> DrawingTypes = Set(
            "horizontalline", "verticalline", "trendline", "channel", "fibretracement", "fibextension",
            "rectangle", "textlabel", "gannfan", "riskreward", "anchoredvwap", "measuretool", "gannbox",
            "andrewspitchfork", "anglefib", "fibtimezone", "abcdpattern", "xabcdpattern",
            "headandshoulders", "trianglepattern", "elliottimpulse");

        private static HashSet<string> Set(params string[] words) => new(words, StringComparer.Ordinal);
    }
}
