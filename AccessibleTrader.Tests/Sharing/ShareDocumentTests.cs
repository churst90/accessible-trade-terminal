using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Tests.Sharing
{
    /// <summary>
    /// ShareDocument v1: what the relay, the website and the desktop all agree on. Every refusal test
    /// starts from <see cref="Good"/>, which <see cref="A_good_document_is_accepted"/> proves good,
    /// and changes one thing.
    /// </summary>
    public sealed class ShareDocumentTests
    {
        internal static ShareDocument Good(int bars = 3)
        {
            long t0 = 1_798_718_400_000;
            return new ShareDocument
            {
                Id = "q3Vb7kP0xYw2LmN8rT5sAa1c",
                Owner = new ShareOwner { Name = "Cody" },
                ChangedAt = 1_798_725_900_000,
                Source = new ShareSource { Kind = "desktop", AppVersion = "2.23.0", OwnerOnline = true },
                Instrument = new ShareInstrument { Market = "Crypto", Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h", WebsiteLoadable = true },
                View = new ShareView
                {
                    ChartType = "candles",
                    Scale = new ShareScale { Mode = "regular" },
                    PaneHeights = [0.7, 0.3],
                },
                Bars = new ShareBars
                {
                    Time = Enumerable.Range(0, bars).Select(i => t0 + i * 3_600_000L).ToArray(),
                    Open = Enumerable.Range(0, bars).Select(i => 100.0 + i).ToArray(),
                    High = Enumerable.Range(0, bars).Select(i => 101.0 + i).ToArray(),
                    Low = Enumerable.Range(0, bars).Select(i => 99.0 + i).ToArray(),
                    Close = Enumerable.Range(0, bars).Select(i => 100.5 + i).ToArray(),
                    Volume = Enumerable.Range(0, bars).Select(i => 10.0 + i).ToArray(),
                },
                Series =
                [
                    new ShareSeries
                    {
                        Id = "rsi-1", Name = "RSI 14", Kind = "builtin", Pane = 1,
                        Outputs = [new ShareOutput { Name = "RSI", Style = "line", Color = "#7e57c2",
                            Values = Enumerable.Range(0, bars).Select(i => i == 0 ? (double?)null : 50.0 + i).ToArray() }],
                        Levels = [30, 70],
                    },
                ],
                Drawings =
                [
                    new ShareDrawing
                    {
                        Id = "d1", Type = "trendline", Color = "#ff9800", Label = "Support",
                        Points = [new SharePoint { Time = t0, Price = 99 }, new SharePoint { Time = t0 + 3_600_000, Price = 100 }],
                    },
                ],
            };
        }

        private static string Json(ShareDocument d)
        {
            Assert.True(ShareDocumentCodec.TryWrite(d, out var json, out var why), why);
            return json;
        }

        /// <summary>Valid under every count cap, yet far over the byte cap.</summary>
        internal static ShareDocument Heavy()
        {
            var d = Good(ShareWords.MaxBars);
            d.Series = Enumerable.Range(0, 30).Select(s => new ShareSeries
            {
                Id = "s" + s, Name = "Series " + s, Kind = "builtin", Pane = 1,
                Outputs = Enumerable.Range(0, ShareWords.MaxOutputsPerSeries).Select(o => new ShareOutput
                {
                    Name = "Out" + o, Style = "line",
                    Values = Enumerable.Range(0, ShareWords.MaxBars).Select(i => (double?)(1234.56789 + i * 1.000123 + s + o)).ToArray(),
                }).ToList(),
            }).ToList();
            return d;
        }

        [Fact]
        public void A_document_within_every_count_cap_but_over_the_byte_cap_is_refused_on_write()
        {
            var d = Heavy();
            Assert.True(ShareDocumentValidator.Validate(d, out var counted), counted);
            Assert.False(ShareDocumentCodec.TryWrite(d, out var json, out var why));
            Assert.Equal("The chart is too large to share.", why);
            Assert.Equal("", json);
        }

        private static bool Reads(string json, out string why) => ShareDocumentCodec.TryRead(json, out _, out why);

        private static string Edit(Action<JsonObject> change)
        {
            var node = JsonNode.Parse(Json(Good()))!.AsObject();
            change(node);
            return node.ToJsonString();
        }

        [Fact]
        public void A_good_document_is_accepted()
        {
            Assert.True(ShareDocumentValidator.Validate(Good(), out var why), why);
            Assert.True(Reads(Json(Good()), out why), why);
        }

        [Fact]
        public void A_round_trip_is_stable()
        {
            string first = Json(Good());
            Assert.True(ShareDocumentCodec.TryRead(first, out var back, out var why), why);
            string second = Json(back);
            Assert.Equal(first, second);
            Assert.Equal(3, back.Bars!.Time!.Length);
            Assert.Null(back.Series![0].Outputs![0].Values![0]);
            Assert.Equal(51.0, back.Series[0].Outputs![0].Values![1]);
            Assert.Equal("Support", back.Drawings![0].Label);
        }

        [Fact]
        public void Unknown_fields_are_ignored()
        {
            string json = Edit(o => { o["futureThing"] = new JsonObject { ["x"] = 1 }; o["view"]!["extra"] = true; });
            Assert.True(Reads(json, out var why), why);
        }

        [Fact]
        public void A_higher_version_is_refused()
        {
            Assert.False(Reads(Edit(o => o["version"] = 2), out var why));
            Assert.Contains("newer", why);
            Assert.False(Reads(Edit(o => o["version"] = 0), out _));
        }

        [Fact]
        public void The_wrong_format_is_refused()
        {
            Assert.False(Reads(Edit(o => o["format"] = "something.else"), out _));
        }

        // ── Caps ────────────────────────────────────────────────────────────────────

        [Fact]
        public void More_than_the_most_bars_is_refused()
        {
            Assert.True(ShareDocumentValidator.Validate(Good(ShareWords.MaxBars), out var why), why);
            Assert.False(ShareDocumentValidator.Validate(Good(ShareWords.MaxBars + 1), out why));
            Assert.Contains("too many bars", why);
        }

        [Fact]
        public void More_than_the_most_series_drawings_or_points_is_refused()
        {
            var tooManySeries = Good();
            tooManySeries.Series = Enumerable.Range(0, ShareWords.MaxSeries + 1).Select(i => new ShareSeries
            {
                Id = "s" + i, Name = "S" + i, Kind = "builtin", Pane = 0, Outputs = [],
            }).ToList();
            Assert.False(ShareDocumentValidator.Validate(tooManySeries, out _));

            var tooManyDrawings = Good();
            tooManyDrawings.Drawings = Enumerable.Range(0, ShareWords.MaxDrawings + 1).Select(i => new ShareDrawing
            {
                Id = "d" + i, Type = "horizontalline", Points = [],
            }).ToList();
            Assert.False(ShareDocumentValidator.Validate(tooManyDrawings, out _));

            var tooManyPoints = Good();
            tooManyPoints.Drawings![0].Points = Enumerable.Range(0, ShareWords.MaxPointsPerDrawing + 1)
                .Select(i => new SharePoint { Time = 1000 + i, Price = 1 }).ToList();
            Assert.False(ShareDocumentValidator.Validate(tooManyPoints, out _));

            var tooManyOutputs = Good();
            tooManyOutputs.Series![0].Outputs = Enumerable.Range(0, ShareWords.MaxOutputsPerSeries + 1).Select(i => new ShareOutput
            {
                Name = "o" + i, Style = "line", Values = new double?[3],
            }).ToList();
            Assert.False(ShareDocumentValidator.Validate(tooManyOutputs, out _));
        }

        [Fact]
        public void Text_over_the_size_cap_is_refused_before_it_is_parsed()
        {
            string big = "{\"format\":\"accessibletrader.share\",\"pad\":\"" + new string('x', ShareWords.MaxBytes) + "\"}";
            Assert.False(Reads(big, out var why));
            Assert.Contains("too large", why);
        }

        [Fact]
        public void Nesting_deeper_than_the_cap_is_refused()
        {
            var deep = new StringBuilder();
            for (int i = 0; i < ShareWords.MaxDepth + 4; i++) deep.Append("{\"a\":");
            deep.Append('1');
            for (int i = 0; i < ShareWords.MaxDepth + 4; i++) deep.Append('}');
            string json = Edit(o => o["app"] = JsonNode.Parse(deep.ToString()));
            Assert.False(Reads(json, out _));
        }

        // ── Numbers ─────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData("open")]
        [InlineData("high")]
        [InlineData("low")]
        [InlineData("close")]
        [InlineData("volume")]
        public void A_bar_that_is_not_finite_is_refused(string column)
        {
            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                var d = Good();
                var col = column switch { "open" => d.Bars!.Open, "high" => d.Bars!.High, "low" => d.Bars!.Low, "close" => d.Bars!.Close, _ => d.Bars!.Volume };
                col![1] = bad;
                Assert.False(ShareDocumentValidator.Validate(d, out var why), column + bad);
                Assert.Contains("not a number", why);
                Assert.False(ShareDocumentCodec.TryWrite(d, out _, out _));
            }
        }

        [Fact]
        public void A_series_value_level_or_point_that_is_not_finite_is_refused()
        {
            var value = Good();
            value.Series![0].Outputs![0].Values![2] = double.NaN;
            Assert.False(ShareDocumentValidator.Validate(value, out var why));
            Assert.Contains("not a number", why);

            var level = Good();
            level.Series![0].Levels = [30, double.PositiveInfinity];
            Assert.False(ShareDocumentValidator.Validate(level, out _));

            var point = Good();
            point.Drawings![0].Points![0].Price = double.NaN;
            Assert.False(ShareDocumentValidator.Validate(point, out _));

            var height = Good();
            height.View!.PaneHeights = [double.NaN];
            Assert.False(ShareDocumentValidator.Validate(height, out _));
        }

        [Fact]
        public void A_number_written_as_a_word_or_too_big_to_hold_is_refused_on_read()
        {
            string good = Json(Good());
            Assert.False(Reads(good.Replace("\"open\":[100", "\"open\":[NaN,100"), out _));
            Assert.False(Reads(good.Replace("\"open\":[100", "\"open\":[\"NaN\",100"), out _));
            Assert.False(Reads(good.Replace("\"open\":[100", "\"open\":[1e999,100"), out _));
            Assert.False(Reads(good.Replace("\"open\":[100", "\"open\":[Infinity,100"), out _));
        }

        // ── Columns ─────────────────────────────────────────────────────────────────

        [Fact]
        public void Bar_columns_of_different_lengths_are_refused()
        {
            foreach (var cut in new Action<ShareBars>[]
            {
                b => b.Open = b.Open![..2], b => b.High = b.High![..2], b => b.Low = b.Low![..2],
                b => b.Close = b.Close![..2], b => b.Volume = b.Volume![..2],
                b => b.Time = b.Time![..2],
            })
            {
                var d = Good();
                cut(d.Bars!);
                Assert.False(ShareDocumentValidator.Validate(d, out var why));
                Assert.Contains("same length", why);
            }
        }

        [Fact]
        public void A_series_column_that_is_not_the_length_of_the_bars_is_refused()
        {
            var d = Good();
            d.Series![0].Outputs![0].Values = new double?[2];
            Assert.False(ShareDocumentValidator.Validate(d, out var why));
            Assert.Contains("same length", why);
            var longer = Good();
            longer.Series![0].Outputs![0].Values = new double?[4];
            Assert.False(ShareDocumentValidator.Validate(longer, out _));
        }

        [Fact]
        public void Bars_out_of_time_order_or_repeated_are_refused()
        {
            var d = Good();
            (d.Bars!.Time![0], d.Bars.Time[1]) = (d.Bars.Time[1], d.Bars.Time[0]);
            Assert.False(ShareDocumentValidator.Validate(d, out _));
            var same = Good();
            same.Bars!.Time![1] = same.Bars.Time[0];
            Assert.False(ShareDocumentValidator.Validate(same, out _));
        }

        [Fact]
        public void A_chart_with_no_bars_is_refused()
        {
            Assert.False(ShareDocumentValidator.Validate(Good(0), out _));
        }

        // ── Words ───────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData("chartType")]
        [InlineData("scale")]
        [InlineData("bricks")]
        [InlineData("source")]
        [InlineData("kind")]
        [InlineData("style")]
        [InlineData("drawing")]
        public void A_word_that_is_not_in_the_list_is_refused(string which)
        {
            var d = Good();
            switch (which)
            {
                case "chartType": d.View!.ChartType = "candlesticks"; break;
                case "scale": d.View!.Scale!.Mode = "Regular"; break;
                case "bricks": d.View!.Bricks = new ShareBricks { Type = "candles", BoxSize = 1 }; break;
                case "source": d.Source!.Kind = "phone"; break;
                case "kind": d.Series![0].Kind = "plugin"; break;
                case "style": d.Series![0].Outputs![0].Style = "sparkles"; break;
                case "drawing": d.Drawings![0].Type = "None"; break;
            }
            Assert.False(ShareDocumentValidator.Validate(d, out _), which);
        }

        [Fact]
        public void Every_chart_type_style_kind_and_scale_in_the_lists_is_accepted()
        {
            foreach (var w in ShareWords.ChartTypes)
            {
                var d = Good();
                d.View!.ChartType = w;
                Assert.True(ShareDocumentValidator.Validate(d, out var why), w + why);
            }
            foreach (var w in ShareWords.OutputStyles) { var d = Good(); d.Series![0].Outputs![0].Style = w; Assert.True(ShareDocumentValidator.Validate(d, out _), w); }
            foreach (var w in ShareWords.SeriesKinds) { var d = Good(); d.Series![0].Kind = w; Assert.True(ShareDocumentValidator.Validate(d, out _), w); }
            foreach (var w in ShareWords.ScaleModes) { var d = Good(); d.View!.Scale!.Mode = w; Assert.True(ShareDocumentValidator.Validate(d, out _), w); }
            foreach (var w in ShareWords.DrawingTypes) { var d = Good(); d.Drawings![0].Type = w; Assert.True(ShareDocumentValidator.Validate(d, out _), w); }
        }

        // ── Text ────────────────────────────────────────────────────────────────────

        [Fact]
        public void Text_is_stripped_of_markup_and_control_characters_on_read()
        {
            string json = Edit(o =>
            {
                o["owner"]!["name"] = "Co<b>dy\u0007‮";
                o["series"]![0]!["name"] = "RSI\n14 <script>";
                o["drawings"]![0]!["label"] = "Sup​port\r\n" + new string('x', 600);
            });
            Assert.True(ShareDocumentCodec.TryRead(json, out var d, out var why), why);
            Assert.Equal("Cobdy", d.Owner!.Name);
            Assert.Equal("RSI 14 script", d.Series![0].Name);
            Assert.StartsWith("Support", d.Drawings![0].Label);
            Assert.DoesNotContain('\n', d.Drawings[0].Label!);
            Assert.Equal(ShareWords.MaxText, d.Drawings[0].Label!.Length);
        }

        [Fact]
        public void Text_that_is_still_not_plain_is_refused_by_the_validator()
        {
            var d = Good();
            d.Owner!.Name = "Co<dy";
            Assert.False(ShareDocumentValidator.Validate(d, out _));
            d.Owner.Name = new string('a', ShareWords.MaxOwnerName + 1);
            Assert.False(ShareDocumentValidator.Validate(d, out _));
        }

        [Fact]
        public void A_name_that_is_empty_after_cleaning_is_refused()
        {
            Assert.False(Reads(Edit(o => o["owner"]!["name"] = "<>\u0007"), out _));
        }

        [Fact]
        public void A_colour_that_is_not_a_colour_is_refused()
        {
            var d = Good();
            d.Series![0].Outputs![0].Color = "red; background:url(x)";
            Assert.False(ShareDocumentValidator.Validate(d, out _));
            d.Series[0].Outputs![0].Color = "#12345";
            Assert.False(ShareDocumentValidator.Validate(d, out _));
            d.Series[0].Outputs![0].Color = "#12345678";
            Assert.True(ShareDocumentValidator.Validate(d, out _));
        }

        [Fact]
        public void Repeated_ids_are_refused()
        {
            var d = Good();
            d.Series!.Add(new ShareSeries { Id = "RSI-1", Name = "Again", Kind = "builtin", Outputs = [] });
            Assert.False(ShareDocumentValidator.Validate(d, out _));
            var g = Good();
            g.Drawings!.Add(new ShareDrawing { Id = "d1", Type = "horizontalline", Points = [] });
            Assert.False(ShareDocumentValidator.Validate(g, out _));
        }

        [Fact]
        public void Missing_pieces_are_refused_not_crashed_on()
        {
            foreach (var cut in new[] { "owner", "source", "instrument", "view", "bars" })
                Assert.False(Reads(Edit(o => o.Remove(cut)), out _), cut);
            Assert.False(Reads("[]", out _));
            Assert.False(Reads("not json", out _));
            Assert.False(Reads("", out _));
            Assert.False(Reads("null", out _));
        }
    }
}
