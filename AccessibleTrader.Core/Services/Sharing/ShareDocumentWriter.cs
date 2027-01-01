using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>What the writer needs besides the tab: the bars, each series' computed values, and who is sharing.</summary>
    public sealed class ShareBuildInput
    {
        public required TabConfiguration Tab { get; init; }
        /// <summary>The bars as loaded, oldest first. Only the newest <see cref="ShareWords.MaxBars"/> are shared.</summary>
        public required IReadOnlyList<Ohlcv> Bars { get; init; }
        /// <summary>Each series' computed values by series id, parallel to <see cref="Bars"/>.</summary>
        public required IReadOnlyDictionary<string, SeriesDataBuffer> SeriesData { get; init; }
        public required ShareCheckResult Check { get; init; }
        public required string ShareId { get; init; }
        public required string OwnerName { get; init; }
        public required DateTimeOffset ChangedAt { get; init; }
        public string AppVersion { get; init; } = "";
        public bool OwnerOnline { get; init; } = true;
    }

    /// <summary>
    /// <b>A tab, its bars and its computed values, as a ShareDocument.</b> Only what
    /// <see cref="ShareCheck"/> included goes in; a Pine, C# or plugin indicator goes as its values
    /// (<c>kind: custom</c>), never its code. The result is validated and written through
    /// <see cref="ShareDocumentCodec.TryWrite"/>, so what this returns is what a reader accepts.
    /// </summary>
    public static class ShareDocumentWriter
    {
        public static bool TryBuild(ShareBuildInput input, out ShareDocument doc, out string why, out IReadOnlyList<string> skipped)
        {
            var skippedList = new List<string>();
            skipped = skippedList;
            doc = new ShareDocument();
            why = "";
            var tab = input.Tab;
            if (input.Check.Blocked) { why = "This chart cannot be shared with these choices."; return false; }

            int total = input.Bars.Count;
            int first = Math.Max(0, total - ShareWords.MaxBars);
            int n = total - first;

            var bars = new ShareBars
            {
                Time = new long[n], Open = new double[n], High = new double[n],
                Low = new double[n], Close = new double[n], Volume = new double[n],
            };
            for (int k = 0; k < n; k++)
            {
                var b = input.Bars[first + k];
                bars.Time[k] = Ms(b.Date);
                bars.Open[k] = b.Open; bars.High[k] = b.High; bars.Low[k] = b.Low;
                bars.Close[k] = b.Close; bars.Volume[k] = b.Volume;
            }

            var included = new HashSet<string>(input.Check.IncludedSeriesIds, StringComparer.OrdinalIgnoreCase);
            var panes = new List<string> { "Main" };
            var series = new List<ShareSeries>();
            var drawings = new List<ShareDrawing>();

            foreach (var s in tab.Series ?? [])
            {
                if (!included.Contains(s.Id)) continue;
                if (s.Drawing is { Type: not DrawingType.None } d)
                {
                    drawings.Add(BuildDrawing(s, d));
                    continue;
                }

                string pane = string.IsNullOrWhiteSpace(s.Pane) ? "Main" : s.Pane;
                int paneIndex = panes.FindIndex(p => string.Equals(p, pane, StringComparison.OrdinalIgnoreCase));
                if (paneIndex < 0) { panes.Add(pane); paneIndex = panes.Count - 1; }

                input.Check.Origins.TryGetValue(s.Id, out var origin);
                var outputs = new List<ShareOutput>();
                input.SeriesData.TryGetValue(s.Id, out var buffer);
                foreach (var c in s.Components ?? [])
                {
                    if (!c.IsVisible) continue;
                    var style = StyleOf(c.DisplayType);
                    if (style == null) continue;
                    if (buffer == null || !buffer.ComponentData.TryGetValue(c.Name, out var values)
                        || values.Length != total)
                    {
                        // Values that do not line up with the bars would land on the wrong bars.
                        skippedList.Add($"{DisplayName(s)}: {(string.IsNullOrEmpty(c.DisplayName) ? c.Name : c.DisplayName)}");
                        continue;
                    }
                    var column = new double?[n];
                    for (int k = 0; k < n; k++)
                    {
                        double v = values[first + k];
                        column[k] = double.IsFinite(v) ? v : null;
                    }
                    outputs.Add(new ShareOutput
                    {
                        Name = string.IsNullOrEmpty(c.DisplayName) ? c.Name : c.DisplayName,
                        Style = style,
                        Color = string.IsNullOrWhiteSpace(c.ColorHex) ? null : c.ColorHex,
                        Values = column,
                    });
                    if (outputs.Count >= ShareWords.MaxOutputsPerSeries) break;
                }

                series.Add(new ShareSeries
                {
                    Id = s.Id,
                    Name = DisplayName(s),
                    Kind = origin switch
                    {
                        IndicatorOrigin.BuiltIn => ShareWords.KindBuiltIn,
                        IndicatorOrigin.MyData => ShareWords.KindMyData,
                        _ => ShareWords.KindCustom,
                    },
                    Pane = paneIndex,
                    Outputs = outputs,
                    Levels = s.Levels.Where(l => l.IsVisible && double.IsFinite(l.Value)).Select(l => l.Value)
                        .Take(ShareWords.MaxLevelsPerSeries).ToList(),
                });
            }

            var style2 = tab.ChartStyle;
            string chartType = ChartTypeOf(style2);
            doc = new ShareDocument
            {
                Id = input.ShareId,
                Owner = new ShareOwner { Name = input.OwnerName },
                ChangedAt = input.ChangedAt.ToUnixTimeMilliseconds(),
                Source = new ShareSource
                {
                    Kind = ShareWords.SourceDesktop, AppVersion = input.AppVersion, OwnerOnline = input.OwnerOnline,
                },
                Instrument = new ShareInstrument
                {
                    Market = tab.Market, Provider = tab.Provider, Symbol = tab.Symbol, Timeframe = tab.Timeframe,
                    WebsiteLoadable = input.Check.WebsiteLoadable,
                },
                View = new ShareView
                {
                    ChartType = chartType,
                    HeikinAshi = tab.IsHeikinAshi,
                    Bricks = style2.IsBrickStyle()
                        ? new ShareBricks { Type = chartType, BoxSize = double.IsFinite(tab.BrickBoxSize) && tab.BrickBoxSize > 0 ? tab.BrickBoxSize : 0 }
                        : null,
                    Scale = new ShareScale
                    {
                        Mode = tab.ScaleMode switch
                        {
                            PriceScaleMode.Percent => "percent",
                            PriceScaleMode.IndexedTo100 => "indexed",
                            _ => ShareWords.ScaleRegular,
                        },
                        Log = tab.IsLogScale,
                        Inverted = tab.IsPriceInverted,
                    },
                    PaneHeights = PaneHeights(tab, panes),
                },
                Bars = bars,
                Series = series,
                Drawings = drawings,
            };

            return ShareDocumentCodec.TryWrite(doc, out _, out why);
        }

        /// <summary>Builds the document and its text in one step.</summary>
        public static bool TryWrite(ShareBuildInput input, out string json, out string why, out IReadOnlyList<string> skipped)
        {
            json = "";
            if (!TryBuild(input, out var doc, out why, out skipped)) return false;
            return ShareDocumentCodec.TryWrite(doc, out json, out why);
        }

        private static long Ms(DateTime t) =>
            new DateTimeOffset(DateTime.SpecifyKind(t, t.Kind == DateTimeKind.Local ? DateTimeKind.Local : DateTimeKind.Utc)).ToUnixTimeMilliseconds();

        private static string DisplayName(SeriesConfig s) =>
            !string.IsNullOrWhiteSpace(s.FriendlyName) ? s.FriendlyName
            : !string.IsNullOrWhiteSpace(s.Name) ? s.Name
            : s.IndicatorCode;

        private static string ChartTypeOf(PriceChartStyle style) => style switch
        {
            PriceChartStyle.Candles => "candles",
            PriceChartStyle.Line => "line",
            PriceChartStyle.Area => "area",
            PriceChartStyle.Renko => "renko",
            PriceChartStyle.RangeBars => "rangebars",
            PriceChartStyle.LineBreak => "linebreak",
            PriceChartStyle.Kagi => "kagi",
            PriceChartStyle.PointAndFigure => "pointandfigure",
            PriceChartStyle.Bars => "bars",
            PriceChartStyle.HollowCandles => "hollowcandles",
            PriceChartStyle.Baseline => "baseline",
            PriceChartStyle.HighLow => "highlow",
            PriceChartStyle.HlcArea => "hlcarea",
            PriceChartStyle.VolumeCandles => "volumecandles",
            _ => "candles",
        };

        /// <summary>The share word for an output's display type, or null when it is not shared (fills, profiles, candles).</summary>
        private static string? StyleOf(ComponentDisplayType t) => t switch
        {
            ComponentDisplayType.Line or ComponentDisplayType.Oscillator => "line",
            ComponentDisplayType.Bar or ComponentDisplayType.Histogram => "histogram",
            ComponentDisplayType.Area or ComponentDisplayType.Gradient or ComponentDisplayType.ZeroArea => "area",
            ComponentDisplayType.StepLine => "step",
            ComponentDisplayType.Dot or ComponentDisplayType.Arrow or ComponentDisplayType.ZeroDot
                or ComponentDisplayType.TriangleUp or ComponentDisplayType.TriangleDown or ComponentDisplayType.Diamond
                or ComponentDisplayType.Square or ComponentDisplayType.Cross => "markers",
            _ => null,
        };

        private static List<double> PaneHeights(TabConfiguration tab, List<string> panes)
        {
            var ratios = tab.PaneHeightRatios ?? new();
            var list = new List<double>();
            foreach (var p in panes)
            {
                var hit = ratios.FirstOrDefault(kv => string.Equals(kv.Key, p, StringComparison.OrdinalIgnoreCase));
                if (hit.Key == null || !float.IsFinite(hit.Value) || hit.Value <= 0f || hit.Value > 1f) return [];
                list.Add(hit.Value);
            }
            return list;
        }

        private static ShareDrawing BuildDrawing(SeriesConfig s, DrawingData d)
        {
            var points = new List<SharePoint>();
            void Add(DateTime? t, double? p)
            {
                if (t is { } time && p is { } price && double.IsFinite(price)) points.Add(new SharePoint { Time = Ms(time), Price = price });
            }
            Add(d.AnchorDate1, d.AnchorPrice1); Add(d.AnchorDate2, d.AnchorPrice2); Add(d.AnchorDate3, d.AnchorPrice3);
            Add(d.AnchorDate4, d.AnchorPrice4); Add(d.AnchorDate5, d.AnchorPrice5); Add(d.AnchorDate6, d.AnchorPrice6);
            string? colour = s.Components?.FirstOrDefault()?.ColorHex;
            return new ShareDrawing
            {
                Id = s.Id,
                Type = d.Type.ToString().ToLowerInvariant(),
                Color = string.IsNullOrWhiteSpace(colour) ? null : colour,
                Label = string.IsNullOrWhiteSpace(d.Text) ? null : d.Text,
                Points = points,
            };
        }
    }
}
