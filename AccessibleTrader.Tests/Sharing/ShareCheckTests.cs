using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.Sharing
{
    /// <summary>
    /// What a share would send and what the sharer is told first (ShareCheck), and the writer that
    /// turns a tab into a ShareDocument. Warn first, then allow: a warning never blocks.
    /// </summary>
    public sealed class ShareCheckTests
    {
        private static readonly Func<string, bool> Hosted = p => p is "Kraken" or "Binance" or "Twelve Data" or "My Data";

        private static IndicatorOrigin Origin(string code) =>
            code.StartsWith("PINE_", StringComparison.Ordinal) ? IndicatorOrigin.Pine
            : code.StartsWith("CS_", StringComparison.Ordinal) ? IndicatorOrigin.CSharp
            : code.StartsWith("PLUG_", StringComparison.Ordinal) ? IndicatorOrigin.Plugin
            : code.StartsWith("MYDATA_", StringComparison.Ordinal) ? IndicatorOrigin.MyData
            : IndicatorOrigin.BuiltIn;

        private static SeriesConfig Indicator(string id, string code, string name, string pane = "Pane 1")
        {
            var s = new SeriesConfig { Id = id, Name = name, FriendlyName = name, IndicatorCode = code, Pane = pane };
            s.Components.Add(new ComponentConfig { Name = "Value", DisplayName = "Value", ColorHex = "#7e57c2", DisplayType = ComponentDisplayType.Line });
            return s;
        }

        private static TabConfiguration Tab(string provider = "Kraken", params SeriesConfig[] series) => new()
        {
            Market = "Crypto", Provider = provider, Symbol = "BTCUSDT", Timeframe = "1h",
            Series = series.ToList(),
            PaneHeightRatios = new() { ["Main"] = 0.7f, ["Pane 1"] = 0.3f },
        };

        private static ShareCheckResult Check(TabConfiguration tab, ShareOptions? o = null) =>
            ShareCheck.Evaluate(tab, o ?? new ShareOptions(), Origin, Hosted);

        private static ShareReason? Reason(ShareCheckResult r, ShareReasonKind k) => r.Reasons.FirstOrDefault(x => x.Kind == k);

        // ── Defaults ────────────────────────────────────────────────────────────────

        [Fact]
        public void Custom_indicators_are_on_by_default_and_My_Data_is_off()
        {
            var o = new ShareOptions();
            Assert.True(o.IncludeCustomIndicators);
            Assert.False(o.IncludeMyData);
        }

        [Fact]
        public void A_plain_chart_with_built_in_indicators_needs_no_warning()
        {
            var r = Check(Tab("Kraken", Indicator("rsi-1", "RSI", "RSI 14")));
            Assert.Empty(r.Reasons);
            Assert.False(r.NeedsConfirmation);
            Assert.False(r.Blocked);
            Assert.True(r.WebsiteLoadable);
            Assert.Equal(new[] { "rsi-1" }, r.IncludedSeriesIds);
        }

        // ── Each warn branch ────────────────────────────────────────────────────────

        [Fact]
        public void The_spoken_line_names_three_and_counts_the_rest_but_the_screen_keeps_five()
        {
            var tab = Tab("Kraken", Enumerable.Range(1, 7).Select(i => Indicator("p" + i, "PINE_" + i, "S" + i)).ToArray());
            var why = Reason(Check(tab), ShareReasonKind.Pine)!;
            Assert.Contains("S1, S2, S3, S4, S5 and 2 more.", why.Text);
            Assert.Contains("S1, S2, S3 and 4 more.", why.SpokenText);
            Assert.DoesNotContain("S4", why.SpokenText);
        }

        [Fact]
        public void The_provider_is_named_by_its_display_name_when_a_mapper_is_given()
        {
            var r = ShareCheck.Evaluate(Tab("poly"), new ShareOptions(), Origin, Hosted, k => k == "poly" ? "Polygon" : k);
            Assert.Contains("Prices come from Polygon, your own feed.", Reason(r, ShareReasonKind.NonHostedProvider)!.Text);
        }

        [Fact]
        public void A_provider_the_website_cannot_load_warns_and_still_shares()
        {
            var r = Check(Tab("Polygon", Indicator("rsi-1", "RSI", "RSI 14")));
            var why = Reason(r, ShareReasonKind.NonHostedProvider);
            Assert.NotNull(why);
            Assert.True(why!.NeedsConfirmation);
            Assert.True(r.NeedsConfirmation);
            Assert.False(r.Blocked);
            Assert.False(r.WebsiteLoadable);
            Assert.Equal(
                "Prices come from Polygon, your own feed. Everyone with the link sees them. Check that Polygon allows this.",
                why.Text);
            Assert.Contains("rsi-1", r.IncludedSeriesIds);
        }

        [Fact]
        public void A_Pine_script_warns_that_values_go_and_the_script_does_not()
        {
            var r = Check(Tab("Kraken", Indicator("p1", "PINE_abc", "My Divergence")));
            var why = Reason(r, ShareReasonKind.Pine);
            Assert.NotNull(why);
            Assert.True(why!.NeedsConfirmation);
            Assert.Equal("Your Pine scripts will be shared: My Divergence. Only their values go, not the code.", why.Text);
            Assert.Contains("p1", r.IncludedSeriesIds);
            Assert.Equal(IndicatorOrigin.Pine, r.Origins["p1"]);
        }

        [Fact]
        public void A_C_sharp_script_warns()
        {
            var r = Check(Tab("Kraken", Indicator("c1", "CS_echo", "Echo Close")));
            var why = Reason(r, ShareReasonKind.CSharp);
            Assert.NotNull(why);
            Assert.True(why!.NeedsConfirmation);
            Assert.Equal("Your C# scripts will be shared: Echo Close. Only their values go, not the code.", why.Text);
            Assert.Contains("c1", r.IncludedSeriesIds);
        }

        [Fact]
        public void A_plugin_indicator_warns()
        {
            var r = Check(Tab("Kraken", Indicator("g1", "PLUG_x", "Their Thing")));
            var why = Reason(r, ShareReasonKind.Plugin);
            Assert.NotNull(why);
            Assert.True(why!.NeedsConfirmation);
            Assert.Equal("Plugins will be shared: Their Thing. Only their values go, not the plugins.", why.Text);
            Assert.Contains("g1", r.IncludedSeriesIds);
        }

        [Fact]
        public void My_Data_warns_when_it_is_turned_on()
        {
            var r = Check(Tab("Kraken", Indicator("m1", "MYDATA_SR_prices", "Company sales")), new ShareOptions { IncludeMyData = true });
            var why = Reason(r, ShareReasonKind.MyData);
            Assert.NotNull(why);
            Assert.True(why!.NeedsConfirmation);
            Assert.Equal("Your My Data will be shared: Company sales. Everyone with the link sees these numbers.", why.Text);
            Assert.Contains("m1", r.IncludedSeriesIds);
        }

        [Fact]
        public void My_Data_is_left_out_by_default_with_a_plain_note()
        {
            var r = Check(Tab("Kraken", Indicator("m1", "MYDATA_SR_prices", "Company sales"), Indicator("rsi-1", "RSI", "RSI 14")));
            Assert.DoesNotContain("m1", r.IncludedSeriesIds);
            Assert.Contains("rsi-1", r.IncludedSeriesIds);
            var note = Reason(r, ShareReasonKind.LeftOutMyData);
            Assert.NotNull(note);
            Assert.False(note!.NeedsConfirmation);
            Assert.Equal("Left out, My Data is off: Company sales.", note.Text);
            Assert.False(r.NeedsConfirmation);
        }

        [Fact]
        public void Custom_indicators_turned_off_are_left_out_with_a_plain_note()
        {
            var r = Check(Tab("Kraken", Indicator("p1", "PINE_a", "Alpha"), Indicator("c1", "CS_b", "Beta"), Indicator("g1", "PLUG_c", "Gamma")),
                new ShareOptions { IncludeCustomIndicators = false });
            Assert.Empty(r.IncludedSeriesIds);
            var note = Reason(r, ShareReasonKind.LeftOutCustom);
            Assert.Equal("Left out, custom indicators are off: Alpha, Beta, Gamma.", note!.Text);
            Assert.False(note.NeedsConfirmation);
            Assert.False(r.NeedsConfirmation);
        }

        [Fact]
        public void A_chart_that_is_My_Data_itself_is_refused_unless_it_is_turned_on()
        {
            var off = Check(Tab("My Data"));
            Assert.True(off.Blocked);
            Assert.False(off.NeedsConfirmation);
            Assert.Equal("This chart is your own imported data. Turn on Include My Data to share it.", off.Reasons.Single().Text);

            var on = Check(Tab("My Data"), new ShareOptions { IncludeMyData = true });
            Assert.False(on.Blocked);
            Assert.True(on.NeedsConfirmation);
            Assert.False(on.WebsiteLoadable);
            Assert.Equal("This chart is your own imported data. Everyone with the link sees it.", Reason(on, ShareReasonKind.MyDataChart)!.Text);
        }

        [Fact]
        public void Drawings_always_go_and_the_charts_own_series_are_the_bars()
        {
            var drawing = new SeriesConfig { Id = "d1", Name = "Trend", Drawing = new DrawingData { Type = DrawingType.TrendLine } };
            var volume = new SeriesConfig { Id = CoreSeriesIds.Volume, IndicatorCode = "VOLUME", Name = "Volume" };
            var profile = new SeriesConfig { Id = CoreSeriesIds.VolumeProfile, IndicatorCode = "VPFR", Name = "Volume profile" };
            var r = Check(Tab("Kraken", drawing, volume, profile));
            Assert.Equal(new[] { "d1" }, r.IncludedSeriesIds);
            Assert.Equal("Left out, not shareable yet: Volume profile.", Reason(r, ShareReasonKind.LeftOutUnsupported)!.Text);
            Assert.False(r.NeedsConfirmation);
        }

        [Fact]
        public void A_long_list_of_names_is_cut_short()
        {
            var many = Enumerable.Range(1, 8).Select(i => Indicator("p" + i, "PINE_" + i, "Script " + i)).ToArray();
            var why = Reason(Check(Tab("Kraken", many)), ShareReasonKind.Pine)!;
            Assert.Contains("Script 5 and 3 more", why.Text);
            Assert.DoesNotContain("Script 6", why.Text);
        }

        [Fact]
        public void Reasons_stack_and_nothing_blocks_but_My_Data_itself()
        {
            var r = Check(Tab("Polygon", Indicator("p1", "PINE_a", "A"), Indicator("c1", "CS_b", "B"), Indicator("g1", "PLUG_c", "C")));
            Assert.Equal(
                new[] { ShareReasonKind.NonHostedProvider, ShareReasonKind.Pine, ShareReasonKind.CSharp, ShareReasonKind.Plugin },
                r.Reasons.Select(x => x.Kind).ToArray());
            Assert.True(r.NeedsConfirmation);
            Assert.False(r.Blocked);
        }

        // ── The engine's own answer ─────────────────────────────────────────────────

        [Fact]
        public void The_engine_tells_where_an_indicator_came_from()
        {
            var custom = new CustomIndicatorRegistry();
            var runtime = new RuntimeIndicatorRegistry();
            var cs = Substitute.For<ICustomIndicator>();
            cs.Id.Returns("ECHO_CLOSE");
            cs.DisplayName.Returns("Echo Close");
            cs.ComponentNames.Returns(new[] { "Close" });
            custom.Register(cs);
            var plugin = Substitute.For<IIndicatorProvider>();
            plugin.Name.Returns("Plug");
            plugin.GetIndicators().Returns(new List<IndicatorMetadata> { new IndicatorMetadata { Code = "PLUG_X", Name = "Plug X" } });
            runtime.Register(plugin);
            var service = new IndicatorService(Array.Empty<IIndicatorProvider>(), NullLogger<IndicatorService>.Instance, custom, runtime);
            IIndicatorEngine engine = new IndicatorEngine(service, custom, Array.Empty<IIndicatorProvider>(), runtime);

            Assert.Equal(IndicatorOrigin.Pine, engine.OriginOf("PINE_abc"));
            Assert.Equal(IndicatorOrigin.MyData, engine.OriginOf("MYDATA_SR_x"));
            Assert.Equal(IndicatorOrigin.CSharp, engine.OriginOf("ECHO_CLOSE"));
            Assert.Equal(IndicatorOrigin.Plugin, engine.OriginOf("PLUG_X"));
            // Unknown is never called built in.
            Assert.Equal(IndicatorOrigin.Plugin, engine.OriginOf("SomebodysPlugin"));
            Assert.Equal(IndicatorOrigin.Plugin, engine.OriginOf(""));
        }

        // ── The writer ──────────────────────────────────────────────────────────────

        private static (List<Ohlcv> bars, Dictionary<string, SeriesDataBuffer> data) Market(int n, params string[] seriesIds)
        {
            var bars = Enumerable.Range(0, n).Select(i =>
                new Ohlcv(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i), 100 + i, 101 + i, 99 + i, 100.5 + i, 10 + i)).ToList();
            var data = seriesIds.ToDictionary(id => id, id => new SeriesDataBuffer
            {
                SeriesId = id,
                ComponentData = new() { ["Value"] = Enumerable.Range(0, n).Select(i => i == 0 ? double.NaN : 50.0 + i).ToArray() },
            });
            return (bars, data);
        }

        private static ShareBuildInput Input(TabConfiguration tab, ShareCheckResult check, List<Ohlcv> bars, Dictionary<string, SeriesDataBuffer> data) => new()
        {
            Tab = tab, Bars = bars, SeriesData = data, Check = check,
            ShareId = "q3Vb7kP0xYw2LmN8rT5sAa1c", OwnerName = "Cody",
            ChangedAt = new DateTimeOffset(2027, 1, 5, 12, 0, 0, TimeSpan.Zero), AppVersion = "2.23.0",
        };

        [Fact]
        public void A_tab_becomes_a_document_a_reader_accepts_and_writes_back_the_same()
        {
            var drawing = new SeriesConfig
            {
                Id = "d1", Name = "Trend", Drawing = new DrawingData
                {
                    Type = DrawingType.TrendLine, Text = "Support",
                    AnchorDate1 = new DateTime(2027, 1, 1, 1, 0, 0, DateTimeKind.Utc), AnchorPrice1 = 101,
                    AnchorDate2 = new DateTime(2027, 1, 1, 3, 0, 0, DateTimeKind.Utc), AnchorPrice2 = 103,
                },
            };
            var rsi = Indicator("rsi-1", "RSI", "RSI 14");
            rsi.Levels.Add(new LevelConfig { Name = "Low", Value = 30 });
            var tab = Tab("Kraken", rsi, drawing);
            tab.ScaleMode = PriceScaleMode.Percent;
            tab.IsLogScale = true;
            tab.IsPriceInverted = true;
            var (bars, data) = Market(4, "rsi-1");

            Assert.True(ShareDocumentWriter.TryWrite(Input(tab, Check(tab), bars, data), out var json, out var why, out var skipped), why);
            Assert.Empty(skipped);
            Assert.True(ShareDocumentCodec.TryRead(json, out var doc, out why), why);
            Assert.True(ShareDocumentCodec.TryWrite(doc, out var again, out why), why);
            Assert.Equal(json, again);

            Assert.Equal("Cody", doc.Owner!.Name);
            Assert.Equal("Kraken", doc.Instrument!.Provider);
            Assert.True(doc.Instrument.WebsiteLoadable);
            Assert.Equal("percent", doc.View!.Scale!.Mode);
            Assert.True(doc.View.Scale.Log);
            Assert.True(doc.View.Scale.Inverted);
            Assert.Equal(new[] { 0.7, 0.3 }, doc.View.PaneHeights!.Select(h => Math.Round(h, 2)).ToArray());
            Assert.Equal(4, doc.Bars!.Time!.Length);
            Assert.Equal(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(), doc.Bars.Time[0]);
            var s = doc.Series!.Single();
            Assert.Equal("builtin", s.Kind);
            Assert.Equal(1, s.Pane);
            Assert.Null(s.Outputs![0].Values![0]);
            Assert.Equal(51.0, s.Outputs[0].Values![1]);
            Assert.Equal(new[] { 30.0 }, s.Levels);
            var g = doc.Drawings!.Single();
            Assert.Equal("trendline", g.Type);
            Assert.Equal(2, g.Points!.Count);
            Assert.Equal("Support", g.Label);
        }

        [Fact]
        public void Custom_series_go_as_values_marked_custom_and_My_Data_stays_home_by_default()
        {
            var tab = Tab("Kraken", Indicator("p1", "PINE_a", "Alpha"), Indicator("m1", "MYDATA_SR_x", "Sales"));
            var (bars, data) = Market(3, "p1", "m1");
            var check = Check(tab);
            Assert.True(ShareDocumentWriter.TryBuild(Input(tab, check, bars, data), out var doc, out var why, out _), why);
            var only = Assert.Single(doc.Series!);
            Assert.Equal("p1", only.Id);
            Assert.Equal("custom", only.Kind);

            var withMy = Check(tab, new ShareOptions { IncludeMyData = true });
            Assert.True(ShareDocumentWriter.TryBuild(Input(tab, withMy, bars, data), out doc, out why, out _), why);
            Assert.Equal("mydata", doc.Series!.Single(x => x.Id == "m1").Kind);
        }

        [Fact]
        public void Values_that_do_not_line_up_with_the_bars_are_skipped_not_shifted()
        {
            var tab = Tab("Kraken", Indicator("rsi-1", "RSI", "RSI 14"));
            var (bars, data) = Market(4, "rsi-1");
            data["rsi-1"].ComponentData["Value"] = new double[] { 1, 2, 3 };
            Assert.True(ShareDocumentWriter.TryBuild(Input(tab, Check(tab), bars, data), out var doc, out var why, out var skipped), why);
            Assert.Empty(doc.Series!.Single().Outputs!);
            Assert.Equal("RSI 14: Value", Assert.Single(skipped));
        }

        [Fact]
        public void Only_the_newest_bars_up_to_the_cap_are_shared_with_their_values()
        {
            var tab = Tab("Kraken", Indicator("rsi-1", "RSI", "RSI 14"));
            var (bars, data) = Market(ShareWords.MaxBars + 10, "rsi-1");
            Assert.True(ShareDocumentWriter.TryBuild(Input(tab, Check(tab), bars, data), out var doc, out var why, out _), why);
            Assert.Equal(ShareWords.MaxBars, doc.Bars!.Time!.Length);
            Assert.Equal(bars[10].Close, doc.Bars.Close![0]);
            Assert.Equal(50.0 + 10, doc.Series!.Single().Outputs![0].Values![0]);
        }

        [Fact]
        public void A_bar_that_is_not_a_number_stops_the_share()
        {
            var tab = Tab("Kraken");
            var (bars, data) = Market(3);
            bars[1] = bars[1] with { Close = double.NaN };
            Assert.False(ShareDocumentWriter.TryBuild(Input(tab, Check(tab), bars, data), out _, out var why, out _));
            Assert.Contains("not a number", why);
        }

        [Fact]
        public void A_chart_too_large_to_share_gives_that_reason_not_a_generic_one()
        {
            var tab = Tab("Kraken", Enumerable.Range(0, 30).Select(i => Indicator("s" + i, "RSI", "RSI " + i)).ToArray());
            var (bars, data) = Market(ShareWords.MaxBars, Enumerable.Range(0, 30).Select(i => "s" + i).ToArray());
            foreach (var d in data.Values)
                d.ComponentData["Value"] = Enumerable.Range(0, ShareWords.MaxBars).Select(i => 1234.56789 + i * 1.000123).ToArray();
            foreach (var s in tab.Series)
                for (int k = 1; k < 16; k++) s.Components.Add(new ComponentConfig { Name = "V" + k, DisplayName = "V" + k, ColorHex = "#7e57c2", DisplayType = ComponentDisplayType.Line });
            foreach (var kv in data)
                for (int k = 1; k < 16; k++) kv.Value.ComponentData["V" + k] = kv.Value.ComponentData["Value"];
            Assert.False(ShareDocumentWriter.TryWrite(Input(tab, Check(tab), bars, data), out var json, out var why, out _));
            Assert.Equal("The chart is too large to share.", why);
        }

        [Fact]
        public void A_blocked_chart_is_not_built()
        {
            var tab = Tab("My Data");
            var (bars, data) = Market(3);
            Assert.False(ShareDocumentWriter.TryBuild(Input(tab, Check(tab), bars, data), out _, out _, out _));
        }

        [Fact]
        public void Every_drawing_type_the_app_has_is_a_word_the_format_knows()
        {
            foreach (var t in Enum.GetValues<DrawingType>().Where(t => t != DrawingType.None))
                Assert.Contains(t.ToString().ToLowerInvariant(), ShareWords.DrawingTypes);
        }

        [Fact]
        public void Every_chart_style_the_app_has_is_a_word_the_format_knows()
        {
            foreach (var style in Enum.GetValues<PriceChartStyle>())
            {
                var tab = Tab("Kraken");
                tab.ChartStyle = style;
                tab.BrickBoxSize = 5;
                var (bars, data) = Market(2);
                Assert.True(ShareDocumentWriter.TryBuild(Input(tab, Check(tab), bars, data), out var doc, out var why, out _), style + why);
                Assert.Equal(style.IsBrickStyle(), doc.View!.Bricks != null);
                Assert.Contains(doc.View.ChartType, ShareWords.ChartTypes);
            }
        }
    }
}
