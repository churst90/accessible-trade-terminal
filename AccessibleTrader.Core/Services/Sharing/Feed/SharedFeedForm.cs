using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing.Feed
{
    /// <summary>
    /// Turns a desktop share's document into the chart form the tab applier reads: the provider
    /// "Shared chart", the chart's name as the symbol (a page swaps in its own key, see Retarget), the owner's chart type and scale, and one series
    /// per shared indicator that draws the owner's own values (no indicator is worked out here).
    /// </summary>
    public static class SharedFeedForm
    {
        private static readonly Regex SafeId = new("^[A-Za-z0-9._:-]{1,40}$", RegexOptions.CultureInvariant);

        /// <param name="alias">The name the chart goes by (the owner's instrument), never the share's id.</param>
        public static TabConfiguration Build(string alias, ShareDocument doc)
        {
            var view = doc.View ?? new ShareView();
            var style = StyleOf(view.ChartType);
            var form = new TabConfiguration
            {
                Market = nameof(MarketType.MyData),
                Provider = SharedFeedProvider.ProviderName,
                Symbol = alias,
                Timeframe = string.IsNullOrWhiteSpace(doc.Instrument?.Timeframe) ? "1d" : doc.Instrument!.Timeframe,
                IsHeikinAshi = view.HeikinAshi,
                ChartStyle = style,
                ScaleMode = ScaleOf(view.Scale?.Mode),
                IsLogScale = view.Scale?.Log ?? false,
                IsPriceInverted = view.Scale?.Inverted ?? false,
                BrickBoxSize = view.Bricks is { BoxSize: > 0 } b && double.IsFinite(b.BoxSize) ? b.BoxSize : 0,
                Series = new(),
            };

            var paneNames = new Dictionary<int, string> { [0] = "Main" };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int index = 0;
            foreach (var s in doc.Series ?? new())
            {
                string id = SafeId.IsMatch(s.Id ?? "") && seen.Add(s.Id!) ? s.Id! : $"shared-{index}";
                seen.Add(id);
                index++;
                if (!paneNames.TryGetValue(Math.Max(0, s.Pane), out var pane))
                {
                    pane = Display(s);
                    if (paneNames.Values.Contains(pane, StringComparer.OrdinalIgnoreCase)) pane = $"{pane} {s.Pane}";
                    paneNames[s.Pane] = pane;
                }
                form.Series.Add(new SeriesConfig
                {
                    Id = id,
                    Name = Display(s),
                    FriendlyName = Display(s),
                    IndicatorCode = SharedFeedSeriesProvider.CodeFor(alias, s.Id ?? id),
                    Pane = pane,
                    IsVisible = true,
                });
            }

            var heights = view.PaneHeights ?? new();
            var ordered = paneNames.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();
            if (heights.Count > 0 && heights.Count == ordered.Count && paneNames.Keys.Max() == ordered.Count - 1)
                for (int k = 0; k < heights.Count; k++)
                    form.PaneHeightRatios[ordered[k]] = (float)heights[k];
            return form;
        }

        /// <summary>Points a form built from a share at one page's key: the symbol becomes the key and each
        /// shared series' code names it. The form from the follower carries only the chart's name.</summary>
        public static void Retarget(TabConfiguration form, string key)
        {
            string old = SharedFeedSeriesProvider.Prefix + form.Symbol + "~";
            foreach (var s in form.Series ?? new())
                if (s.IndicatorCode.StartsWith(old, StringComparison.Ordinal))
                    s.IndicatorCode = SharedFeedSeriesProvider.Prefix + key + "~" + s.IndicatorCode[old.Length..];
            form.Symbol = key;
        }

        internal static string Display(ShareSeries s) =>
            string.IsNullOrWhiteSpace(s.Name) ? (string.IsNullOrWhiteSpace(s.Id) ? "Shared series" : s.Id) : s.Name;

        internal static PriceChartStyle StyleOf(string? type) => (type ?? "").ToLowerInvariant() switch
        {
            "line" => PriceChartStyle.Line,
            "area" => PriceChartStyle.Area,
            "renko" => PriceChartStyle.Renko,
            "rangebars" => PriceChartStyle.RangeBars,
            "linebreak" => PriceChartStyle.LineBreak,
            "kagi" => PriceChartStyle.Kagi,
            "pointandfigure" => PriceChartStyle.PointAndFigure,
            "bars" => PriceChartStyle.Bars,
            "hollowcandles" => PriceChartStyle.HollowCandles,
            "baseline" => PriceChartStyle.Baseline,
            "highlow" => PriceChartStyle.HighLow,
            "hlcarea" => PriceChartStyle.HlcArea,
            "volumecandles" => PriceChartStyle.VolumeCandles,
            _ => PriceChartStyle.Candles,
        };

        private static PriceScaleMode ScaleOf(string? mode) => (mode ?? "").ToLowerInvariant() switch
        {
            "percent" => PriceScaleMode.Percent,
            "indexed" or "indexedto100" => PriceScaleMode.IndexedTo100,
            _ => PriceScaleMode.Regular,
        };
    }
}
