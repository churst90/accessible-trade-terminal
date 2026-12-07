using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// The forming-bar heads-up (Settings &gt; Narration, "Narrate indicator signals as they
    /// form"). Cody, 2026-12-02: <i>"when a large green dot or red x appears, it is spoken, if it
    /// disappears it should be spoken"</i>, <i>"have it off by default and apply to any
    /// indicator"</i>. Driven through <see cref="AutoNarrationService"/> on the focused chart,
    /// with its clock set by the test.
    /// </summary>
    public class FormingSignalNarrationTests
    {
        private sealed class CapturingSpeechRouter : ISpeechFeedbackRouter
        {
            public List<string> Spoken { get; } = new();
            public void Speak(string message, bool interrupt = false, SpeechChannel channel = SpeechChannel.Chart) => Spoken.Add(message);
            public void SpeakPoint(WorkspaceState s, WorkspaceState? p, ChartSeries ser, Ohlcv pt, string pfx = "") { }
            public void SpeakProfile(WorkspaceState s, WorkspaceState? p, ChartSeries ser, int bin, string pfx = "") { }
            public void SpeakHeatmap(WorkspaceState s, WorkspaceState? p, ChartSeries ser, int di, int bin, string pfx = "") { }
        }

        private sealed class NoContext : IIndicatorContextAnalyzer
        {
            public void RegisterDefinition(IndicatorContextDefinition def) { }
            public bool HasZoneThresholds(string indicatorCode, string componentName) => false;
            public IndicatorContext? AnalyzeAt(ChartSeries series, string? componentName, int dataIndex) => null;
            public IndicatorContext? Analyze(ChartSeries series, WorkspaceState state) => null;
            public IEnumerable<IndicatorContext> AnalyzeAll(ChartSeries series, WorkspaceState state) => Enumerable.Empty<IndicatorContext>();
        }

        private sealed class FakeSettings : ISettingsManager
        {
            private readonly Dictionary<string, JToken> _store = new();
            public JToken? GetSetting(string keyPath, JToken? defaultValue = null)
                => _store.TryGetValue(keyPath, out var v) ? v : defaultValue;
            public void SetSetting(string keyPath, JToken value) => _store[keyPath] = value;
            public JObject GetEffectiveSettingsForSeries(string seriesId) => new();
            public void SaveSettings() { }
            public void ResetToDefaults() => _store.Clear();
            public void Reload() { }
        }

        private static readonly DateTime T0 = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

        /// <summary>A narrated Cipher B with one dot component, Bull Signal, and a chart to drive it.</summary>
        private sealed class Rig
        {
            public readonly CapturingSpeechRouter Router = new();
            public readonly AppSettings Settings = new(new FakeSettings());
            private readonly MockWorkspaceStore _store = new();
            private readonly SpyEventBus _bus = new();
            private readonly SeriesConfig _cfg;
            private readonly AutoNarrationService _svc;
            public DateTime Now = T0;
            /// <summary>Settings &gt; Speech "Describe how markers and lines are drawn".</summary>
            public bool Looks;

            public Rig(bool on)
            {
                Settings.NarrateFormingSignals = on;
                _cfg = new SeriesConfig { Name = "CipherB", FriendlyName = "Cipher B", IndicatorCode = "CIPHER_B", IsAutoNarrated = true };
                _cfg.Components.Add(new ComponentConfig
                {
                    Name = "Signal", DisplayName = "Bull Signal", DisplayType = ComponentDisplayType.Dot, IsVisible = true,
                    ColorHex = "#FF1744", Thickness = 5f,
                });
                _svc = new AutoNarrationService(_store, _bus, Router, new NoContext(), Settings) { Clock = () => Now };
            }

            /// <summary>
            /// The chart with <paramref name="bars"/> bars, the dot on each bar where
            /// <paramref name="dots"/> says so, at <paramref name="secondsIn"/> seconds past T0.
            /// </summary>
            public void Show(int bars, bool[] dots, double secondsIn, string symbol = "BTCUSDT", string timeframe = "1h")
            {
                Now = T0.AddSeconds(secondsIn);
                var buf = new SeriesDataBuffer { SeriesId = _cfg.Id };
                buf.ComponentData["Signal"] = Enumerable.Range(0, bars)
                    .Select(i => i < dots.Length && dots[i] ? 1.0 : double.NaN).ToArray();
                var series = new ChartSeries(_cfg, buf);
                _store.EmitState(WorkspaceState.Initial with
                {
                    Data = new TimeSeriesBuffer<Ohlcv>(Enumerable.Range(0, bars)
                        .Select(i => new Ohlcv(T0.AddMinutes(i - 100), 100, 110, 95, 105, 1000))),
                    Identity = new ChartIdentity("crypto", "MEXC", symbol, timeframe),
                    ActiveSeries = ImmutableList.Create(series),
                    FocusedSeriesId = series.Id,
                    CurrentDataIndex = bars - 1,
                    InitStatus = InitializationStatus.Ready,
                    DataStatus = DataStatus.Ready,
                    IsSpeechEnabled = true,
                    DescribeSignalLooks = Looks
                });
                _bus.Publish(new RedrawEvent());
            }

            public string All => string.Join(" || ", Router.Spoken);
        }

        private static bool[] DotOn(params int[] bars)
        {
            var d = new bool[20];
            foreach (int b in bars) d[b] = true;
            return d;
        }

        /// <summary>Seeded on 5 bars (bar 4 forming), nothing painted yet.</summary>
        private static Rig Seeded(bool on = true)
        {
            var rig = new Rig(on);
            rig.Show(5, DotOn(), 0);
            rig.Show(5, DotOn(), 0.1);
            return rig;
        }

        [Fact]
        public void Off_by_default()
        {
            Assert.False(new AppSettings(new FakeSettings()).NarrateFormingSignals);
        }

        [Fact]
        public void A_signal_that_stays_three_seconds_on_the_forming_bar_is_spoken_once()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 3.5);
            Assert.Empty(rig.Router.Spoken);               // 2.5 s: not yet

            rig.Show(5, DotOn(4), 4.1);                    // 3.1 s
            string said = Assert.Single(rig.Router.Spoken);
            Assert.StartsWith("BTCUSDT 1h, Cipher B forming: ", said);
            Assert.Contains("Bull Signal", said);

            rig.Show(5, DotOn(4), 6);
            rig.Show(5, DotOn(4), 9);
            Assert.Single(rig.Router.Spoken);              // said once, not every tick
        }

        [Fact]
        public void With_the_setting_off_nothing_is_said_about_the_forming_bar()
        {
            var rig = Seeded(on: false);
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 10);
            rig.Show(5, DotOn(), 20);
            Assert.Empty(rig.Router.Spoken);
        }

        [Fact]
        public void A_signal_that_flickers_inside_three_seconds_is_never_heard()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(), 2);                       // gone at 1 s
            rig.Show(5, DotOn(4), 3);                      // back: the hold starts again
            rig.Show(5, DotOn(), 5.5);                     // 2.5 s, gone again
            rig.Show(5, DotOn(), 12);
            Assert.Empty(rig.Router.Spoken);
        }

        [Fact]
        public void A_spoken_signal_that_stays_away_three_seconds_is_said_gone()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 4.5);                    // forming said
            rig.Show(5, DotOn(), 5);
            rig.Show(5, DotOn(), 7);
            Assert.Single(rig.Router.Spoken);              // 2 s away: not yet

            rig.Show(5, DotOn(), 8.1);
            Assert.Equal(2, rig.Router.Spoken.Count);
            Assert.Equal("BTCUSDT 1h, Cipher B Bull Signal gone.", rig.Router.Spoken[1]);
        }

        [Fact]
        public void A_spoken_signal_that_comes_back_inside_three_seconds_is_not_said_gone()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 4.5);                    // forming said
            rig.Show(5, DotOn(), 5);
            rig.Show(5, DotOn(4), 6);                      // back after 1 s
            rig.Show(5, DotOn(4), 12);
            Assert.Single(rig.Router.Spoken);
        }

        /// <summary>
        /// Said forming, gone when the bar closed: the close says it did not confirm, about the bar
        /// that closed, so before the new bar's open would be named.
        /// </summary>
        [Fact]
        public void At_the_close_a_spoken_signal_that_is_not_on_the_closed_bar_did_not_confirm()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 4.5);                    // forming said
            rig.Show(6, DotOn(), 5);                       // bar 4 closed without it

            Assert.Equal(2, rig.Router.Spoken.Count);
            Assert.Contains("BTCUSDT 1h, Cipher B Bull Signal did not confirm.", rig.Router.Spoken[1]);

            rig.Show(6, DotOn(), 12);                      // nothing carried into the next bar
            Assert.Equal(2, rig.Router.Spoken.Count);
        }

        /// <summary>The vacuity half: one that confirmed is read by the ladder, never "did not confirm".</summary>
        [Fact]
        public void At_the_close_a_spoken_signal_that_confirmed_is_read_by_the_ladder()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 4.5);                    // forming said
            rig.Show(6, DotOn(4), 5);                      // bar 4 closed with it

            Assert.Equal(2, rig.Router.Spoken.Count);
            Assert.Contains("Bull Signal", rig.Router.Spoken[1]);
            Assert.DoesNotContain("did not confirm", rig.All);
            Assert.DoesNotContain("forming", rig.Router.Spoken[1]);
        }

        /// <summary>Two at once: the chart is named once, at the start of the line.</summary>
        [Fact]
        public void The_chart_is_named_once_per_line()
        {
            var id = new ChartIdentity("crypto", "MEXC", "BTCUSDT", "1h");
            Assert.Equal("BTCUSDT 1h, A forming: x. B gone.", AutoNarrationService.OnChart(id, "A forming: x. B gone."));
            Assert.Null(AutoNarrationService.OnChart(id, null));
            Assert.Equal("A gone.", AutoNarrationService.OnChart(ChartIdentity.Empty, "A gone."));
        }

        /// <summary>
        /// With Settings &gt; Speech describing looks, each line ends with the marker's look, as
        /// the ladder's does (Cody, 2026-12-02: "btc 4h, cipher a, momentum turned down, large red
        /// x"). Gone and did-not-confirm say the look it had, since it is no longer drawn.
        /// </summary>
        [Fact]
        public void With_looks_described_each_line_says_what_the_marker_looks_like()
        {
            var rig = Seeded();
            rig.Looks = true;
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 4.5);
            Assert.StartsWith("BTCUSDT 1h, Cipher B forming: ", rig.Router.Spoken[0]);
            Assert.EndsWith(". Large red dot.", rig.Router.Spoken[0]);

            rig.Show(5, DotOn(), 5);
            rig.Show(5, DotOn(), 8.5);
            Assert.Equal("BTCUSDT 1h, Cipher B Bull Signal gone. Large red dot.", rig.Router.Spoken[1]);

            rig.Show(5, DotOn(4), 9);
            rig.Show(5, DotOn(4), 12.5);                   // said forming again
            rig.Show(6, DotOn(), 13);                      // closed without it
            Assert.Contains("BTCUSDT 1h, Cipher B Bull Signal did not confirm. Large red dot.", rig.Router.Spoken[3]);
        }

        /// <summary>One that flickered and was never said is not reported at the close either.</summary>
        [Fact]
        public void At_the_close_an_unspoken_signal_is_not_reported()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(6, DotOn(), 2);
            Assert.DoesNotContain("did not confirm", rig.All);
        }

        /// <summary>
        /// A tab switch. One narrator serves whichever tab is focused, and its watcher used to
        /// start over only when the forming bar's INDEX changed — two charts holding the same
        /// number of bars kept the old chart's signals, so one said on BTC was "gone" three
        /// seconds later under ETH's name (found reading the code 2026-12-06).
        /// </summary>
        [Fact]
        public void A_signal_said_on_one_chart_is_not_said_gone_on_the_next_chart()
        {
            var rig = Seeded();
            rig.Show(5, DotOn(4), 1);
            rig.Show(5, DotOn(4), 4.1);
            Assert.StartsWith("BTCUSDT 1h, Cipher B forming: ", Assert.Single(rig.Router.Spoken));

            // Same bar count, no dot: the other tab.
            rig.Show(5, DotOn(), 5, "ETHUSDT", "4h");
            rig.Show(5, DotOn(), 9, "ETHUSDT", "4h");
            rig.Show(6, DotOn(), 10, "ETHUSDT", "4h");     // and its close: nothing to "not confirm"
            Assert.Single(rig.Router.Spoken);
        }
    }
}
