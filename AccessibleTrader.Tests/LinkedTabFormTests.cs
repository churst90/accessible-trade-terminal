using System.Reactive.Linq;
using System.Reactive.Subjects;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.GoBar;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Tests;

/// <summary>
/// Shared charts piece 2: what crosses between two people's charts is the tab's saved form,
/// read through <see cref="LinkedTabForm.TryRead"/> (cleaned and capped), cut to the series that
/// may cross (<see cref="LinkedTabForm.Crosses"/>), applied in one step
/// (<see cref="WorkspaceInitializer.ApplyLinkedForm"/>), and said as one sentence.
/// Every test runs against the real store and the real indicator engine.
/// </summary>
public sealed class LinkedTabFormTests
{
    private static readonly ChartIdentity Btc1h = new("Crypto", "Kraken", "BTCUSDT", "1h");

    private sealed class Fixture
    {
        public required WorkspaceStore Store { get; init; }
        public required SeriesManagementService Series { get; init; }
        public required WorkspaceInitializer Init { get; init; }
        public required IIndicatorService Indicators { get; init; }
        public required IndicatorEngine Engine { get; init; }
        public required ChartUndoStack Undo { get; init; }
        public required LoadingOrchestrator Orchestrator { get; init; }
        public required LinkedTabApplier Applier { get; init; }
        public required List<string> Recomputed { get; init; }
        public required IEventBus Bus { get; init; }
    }

    /// <summary>The Go bar's load, as far as the applier sees it: the identity changes, or it is refused.</summary>
    private sealed class LoadingOrchestrator : IMarketOrchestrator
    {
        private readonly IWorkspaceStore _store;
        public LoadingOrchestrator(IWorkspaceStore store) => _store = store;

        public GoBarLoadOutcomeKind Answer { get; set; } = GoBarLoadOutcomeKind.Loaded;
        public int LoadCalls { get; private set; }

        public string SelectedMarket { get; set; } = "Crypto";
        public string SelectedAnalyticsType { get; set; } = "";
        public string SelectedProvider { get; set; } = "Kraken";
        public string SelectedSubType { get; set; } = "Spot";
        public string SelectedSymbol { get; set; } = "BTCUSDT";
        public string SelectedTimeframe { get; set; } = "1h";
        public IReadOnlyList<string> AvailableMarkets { get; set; } = new[] { "Crypto" };
        public IReadOnlyList<string> AvailableAnalyticsTypes { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> AvailableProviders { get; set; } = new[] { "Kraken" };
        public IReadOnlyList<string> AvailableSubTypes { get; set; } = new[] { "Spot" };
        public IReadOnlyList<string> AvailableSymbols { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> AvailableTimeframes { get; set; } = new[] { "1h", "4h" };
        public IObservable<MarketOrchestrator.Unit> PipelineUpdated => Observable.Never<MarketOrchestrator.Unit>();
        public IReadOnlyList<string> ProvidersNotOffered { get; set; } = Array.Empty<string>();

        public Task RefreshPipelineAsync() => Task.CompletedTask;
        public Task RefreshProvidersAsync() => Task.CompletedTask;
        public Task RefreshSymbolsAsync() => Task.CompletedTask;
        public Task LoadChartAsync() => Task.CompletedTask;
        public Task<FirstVisitOutcome> OpenFirstVisitChartAsync() => Task.FromResult(FirstVisitOutcome.None);
        public Task LoadRestoredActiveTabAsync() => Task.CompletedTask;
        public Task<ProviderDataShape> GetSelectedProviderDataShapeAsync() => Task.FromResult(ProviderDataShape.Ohlcv);
        public Task LoadChartInNewTabAsync() => Task.CompletedTask;

        public Task<GoBarLoadOutcome> LoadOnActiveTabAsync(string? provider, string? symbol, string? timeframe,
            MarketType? market, string? subType)
        {
            LoadCalls++;
            if (Answer == GoBarLoadOutcomeKind.Loaded)
                _store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", provider!, symbol!, timeframe!)));
            return Task.FromResult(new GoBarLoadOutcome(Answer, provider ?? "", symbol ?? "", timeframe ?? ""));
        }
    }

    private static Fixture Build()
    {
        var bus = new EventBus();
        var store = new WorkspaceStore(bus, new ViewportRangeCalculator(),
            new ViewportNavigationService(), new VolumeStateService());
        var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
        var prefs = new MockIndicatorPreferencesService();
        var factory = new IndicatorModelFactory(styling, prefs);
        var library = new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths());
        var registry = new CustomIndicatorRegistry();
        var providers = new List<IIndicatorProvider>
        {
            new CoreIndicatorProvider(),
            new SkenderTrendProvider(),
            new SkenderBoundedOscillatorProvider(),
        };
        var indicators = new IndicatorService(providers, NullLogger<IndicatorService>.Instance);
        var engine = new IndicatorEngine(indicators, registry, providers);
        var series = new SeriesManagementService(store, bus, factory, styling, library, registry, engine, prefs);
        var undo = new ChartUndoStack();
        var init = new WorkspaceInitializer(series, store, indicators, undo: undo);
        var orchestrator = new LoadingOrchestrator(store);
        var recomputed = new List<string>();
        bus.Subscribe<IndicatorUpdatedEvent>(e => { if (e.SeriesId != null) recomputed.Add(e.SeriesId); });
        return new Fixture
        {
            Store = store, Series = series, Init = init, Indicators = indicators, Engine = engine, Undo = undo,
            Orchestrator = orchestrator, Recomputed = recomputed, Bus = bus,
            Applier = new LinkedTabApplier(store, init, orchestrator, engine, bus),
        };
    }

    private static IndicatorMetadata Meta(IIndicatorService indicators, string code) =>
        indicators.GetAvailableIndicators()
            .First(m => string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>BTC 1h: candles, EMA 5, RSI 7 and a trend line.</summary>
    private static Fixture Seeded()
    {
        var f = Build();
        f.Store.Dispatch(new SetIdentityAction(Btc1h));
        f.Series.RegisterSeriesFromMetadata(Meta(f.Indicators, "CANDLES"));
        f.Series.RegisterSeriesFromMetadata(Meta(f.Indicators, "Ema"),
            new Dictionary<string, object> { ["lookbackPeriods"] = 5 });
        f.Series.RegisterSeriesFromMetadata(Meta(f.Indicators, "Rsi"),
            new Dictionary<string, object> { ["lookbackPeriods"] = 7 });
        f.Store.Dispatch(new AddSeriesAction(new ChartSeries(
            new SeriesConfig { Id = "drawing-1", Name = "Trend (1)", IndicatorCode = "" },
            new SeriesDataBuffer { SeriesId = "drawing-1" })
        {
            Drawing = new DrawingData
            {
                Type = DrawingType.TrendLine,
                AnchorDate1 = new DateTime(2026, 1, 1),
                AnchorPrice1 = 100,
                AnchorDate2 = new DateTime(2026, 2, 1),
                AnchorPrice2 = 120,
            },
        }));
        f.Recomputed.Clear();
        return f;
    }

    private static string EmaId(Fixture f) => f.Store.State.ActiveSeries.Single(s => s.IndicatorCode == "Ema").Id;
    private static string RsiId(Fixture f) => f.Store.State.ActiveSeries.Single(s => s.IndicatorCode == "Rsi").Id;

    /// <summary>The chart's saved form, all series, as a copy (the saved form holds live settings).</summary>
    private static TabConfiguration FormOf(Fixture f) =>
        Newtonsoft.Json.JsonConvert.DeserializeObject<TabConfiguration>(
            LinkedTabForm.Write(WorkspaceLibraryService.CreateTabConfig(f.Store.State)))!;

    private static TabConfiguration Read(string json)
    {
        Assert.True(LinkedTabForm.TryRead(json, out var form, out var why), why);
        return form;
    }

    // ── What crosses ────────────────────────────────────────────────────────────────

    [Fact]
    public void A_captured_tab_reads_back_with_every_series_in_order()
    {
        var f = Seeded();
        var form = Read(f.Applier.CaptureFront());

        Assert.Equal("BTCUSDT", form.Symbol);
        Assert.Equal("Kraken", form.Provider);
        Assert.Equal(f.Store.State.ActiveSeries.Select(s => s.Id), form.Series.Select(s => s.Id));
        Assert.Equal(DrawingType.TrendLine, form.Series.Single(s => s.Id == "drawing-1").Drawing!.Type);
    }

    [Fact]
    public void Only_built_in_indicators_drawings_and_the_charts_own_series_cross()
    {
        var f = Seeded();
        Assert.True(f.Engine.IsBuiltIn("Ema"));
        Assert.True(f.Engine.IsBuiltIn("rsi"));
        Assert.False(f.Engine.IsBuiltIn("PINE_abc123"));
        Assert.False(f.Engine.IsBuiltIn("SomebodysPlugin"));
        Assert.False(f.Engine.IsBuiltIn(""));

        var form = FormOf(f);
        form.Series.Add(new SeriesConfig { Id = "pine-1", Name = "My secret script", IndicatorCode = "PINE_abc123" });
        form.Series.Add(new SeriesConfig { Id = "mine-1", Name = "My data", IndicatorCode = "MYDATA_SR_prices" });
        form.Series.Add(new SeriesConfig { Id = "plug-1", Name = "Plugin thing", IndicatorCode = "SomebodysPlugin" });

        var kept = LinkedTabForm.KeepCrossing(form, f.Engine.IsBuiltIn, out var leftOut);

        Assert.Equal(new[] { "My secret script", "My data", "Plugin thing" }, leftOut);
        Assert.Contains(kept.Series, s => s.Id == CoreSeriesIds.Candles);
        Assert.Contains(kept.Series, s => s.Id == "drawing-1");
        Assert.Contains(kept.Series, s => s.IndicatorCode == "Ema");
        Assert.DoesNotContain(kept.Series, s => s.Id is "pine-1" or "mine-1" or "plug-1");
    }

    [Fact]
    public void A_pine_script_cannot_borrow_a_built_in_name_to_cross()
    {
        // Even if this side somehow knew a Pine code, the prefix alone keeps it home.
        Assert.False(LinkedTabForm.Crosses(new SeriesConfig { Id = "p", IndicatorCode = "PINE_Ema" }, _ => true));
        Assert.False(LinkedTabForm.Crosses(new SeriesConfig { Id = "m", IndicatorCode = "MYDATA_EV_x" }, _ => true));
    }

    [Fact]
    public async Task The_receiver_drops_series_it_does_not_build_in_whatever_the_sender_sent()
    {
        var f = Seeded();
        var form = FormOf(f);
        form.Series.Add(new SeriesConfig { Id = "pine-1", Name = "Script", IndicatorCode = "PINE_abc123" });

        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.True(outcome.Applied);
        Assert.DoesNotContain(f.Store.State.ActiveSeries, s => s.Id == "pine-1");
        Assert.Empty(outcome.Differences);
    }

    // ── What the reader refuses or cleans ───────────────────────────────────────────

    [Fact]
    public void Direction_overrides_and_control_characters_are_taken_out_of_names()
    {
        var f = Seeded();
        var form = FormOf(f);
        form.Series.First(s => s.IndicatorCode == "Ema").FriendlyName = "EMA‮ 02⁦ \u0007bell\r\nline";

        var read = Read(LinkedTabForm.Write(form));

        string name = read.Series.First(s => s.IndicatorCode == "Ema").FriendlyName!;
        Assert.DoesNotContain(name, c => c is '‮' or '⁦' or '\u0007' or '\r' or '\n');
        Assert.StartsWith("EMA 02", name);
    }

    [Fact]
    public void Long_text_is_cut()
    {
        var f = Seeded();
        var form = FormOf(f);
        form.Series.First(s => s.IndicatorCode == "Ema").FriendlyName = new string('x', 5000);

        var read = Read(LinkedTabForm.Write(form));

        Assert.Equal(LinkedTabForm.MaxText, read.Series.First(s => s.IndicatorCode == "Ema").FriendlyName!.Length);
    }

    [Fact]
    public void A_colour_that_is_not_a_colour_goes_back_to_the_default()
    {
        var f = Seeded();
        var json = JObject.Parse(LinkedTabForm.Write(FormOf(f)));
        var ema = (JObject)json["Series"]!.First(s => (string?)s["IndicatorCode"] == "Ema");
        var first = (JObject)ema["Components"]![0]!;
        first["ColorHex"] = "url(javascript:alert(1))";
        first["ColorHexSecondary"] = "#12ab34";

        var read = Read(json.ToString());

        var component = read.Series.First(s => s.IndicatorCode == "Ema").Components[0];
        Assert.Equal(new ComponentConfig().ColorHex, component.ColorHex);
        Assert.Equal("#12ab34", component.ColorHexSecondary);
    }

    [Fact]
    public void Numbers_that_are_not_finite_are_dropped()
    {
        var f = Seeded();
        var json = JObject.Parse(LinkedTabForm.Write(FormOf(f)));
        var ema = (JObject)json["Series"]!.First(s => (string?)s["IndicatorCode"] == "Ema");
        ema["Parameters"]!["lookbackPeriods"] = double.NaN;
        ema["Parameters"]!["other"] = double.PositiveInfinity;

        var read = Read(json.ToString(Newtonsoft.Json.Formatting.None));

        var parameters = read.Series.First(s => s.IndicatorCode == "Ema").Parameters;
        Assert.False(parameters.ContainsKey("lookbackPeriods"));
        Assert.False(parameters.ContainsKey("other"));
    }

    [Fact]
    public void Too_large_or_too_deep_or_not_a_chart_is_refused()
    {
        var f = Seeded();
        var form = FormOf(f);
        form.Series[0].FriendlyName = new string('x', LinkedTabForm.MaxBytes);
        Assert.False(LinkedTabForm.TryRead(LinkedTabForm.Write(form), out _, out var why));
        Assert.Equal("The chart was too large.", why);

        string deep = "{\"Symbol\":\"BTC\",\"x\":" + string.Concat(Enumerable.Repeat("[", 40))
                      + string.Concat(Enumerable.Repeat("]", 40)) + "}";
        Assert.False(LinkedTabForm.TryRead(deep, out _, out why));
        Assert.Equal("The chart was not readable.", why);

        Assert.False(LinkedTabForm.TryRead("[1,2]", out _, out _));
        Assert.False(LinkedTabForm.TryRead("{\"Symbol\":\"BTC\"} trailing", out _, out _));
        Assert.False(LinkedTabForm.TryRead("", out _, out _));
        Assert.False(LinkedTabForm.TryRead("{\"Provider\":\"Kraken\",\"Timeframe\":\"1h\"}", out _, out why));
        Assert.Equal("The chart had no symbol.", why);
    }

    [Fact]
    public void Too_many_series_are_cut_to_the_limit()
    {
        var form = new TabConfiguration { Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h" };
        for (int i = 0; i < 200; i++)
            form.Series.Add(new SeriesConfig { Id = $"ema-{i}", IndicatorCode = "Ema" });

        Assert.Equal(LinkedTabForm.MaxSeries, Read(LinkedTabForm.Write(form)).Series.Count);
    }

    [Fact]
    public void Repeated_or_unusable_ids_and_unknown_kinds_are_dropped()
    {
        const string json = """
            {"Provider":"Kraken","Symbol":"BTCUSDT","Timeframe":"1h","ChartStyle":99,"ScaleMode":42,
             "Series":[
               {"Id":"a","IndicatorCode":"Ema"},
               {"Id":"A","IndicatorCode":"Rsi"},
               {"Id":"has space","IndicatorCode":"Ema"},
               {"Id":"","IndicatorCode":"Ema"},
               {"Id":"no-code"},
               {"Id":"bad-drawing","Drawing":{"Type":999}},
               {"Id":"line","Drawing":{"Type":"TrendLine"}}
             ]}
            """;
        var form = Read(json);

        Assert.Equal(new[] { "a", "line" }, form.Series.Select(s => s.Id));
        Assert.Equal(PriceChartStyle.Candles, form.ChartStyle);
        Assert.Equal(PriceScaleMode.Regular, form.ScaleMode);
    }

    [Fact]
    public void A_type_name_in_the_text_builds_nothing_but_the_form()
    {
        const string json = """
            {"$type":"System.IO.FileInfo, System.IO.FileSystem","Provider":"Kraken","Symbol":"BTCUSDT","Timeframe":"1h",
             "Series":[{"$type":"System.Diagnostics.Process, System","Id":"a","IndicatorCode":"Ema"}]}
            """;
        var form = Read(json);
        Assert.IsType<TabConfiguration>(form);
        Assert.IsType<SeriesConfig>(form.Series.Single());
    }

    // ── Applying ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Applying_someone_elses_form_changes_added_removed_and_changed_series_in_their_order()
    {
        var f = Seeded();
        string ema = EmaId(f), rsi = RsiId(f);
        string rsiName = f.Store.State.ActiveSeries.Single(s => s.Id == rsi).FriendlyName;
        var candles = f.Store.State.ActiveSeries.Single(s => s.Id == CoreSeriesIds.Candles);
        var drawing = f.Store.State.ActiveSeries.Single(s => s.Id == "drawing-1");

        var form = FormOf(f);
        var emaForm = form.Series.Single(s => s.Id == ema);
        emaForm.Parameters["lookbackPeriods"] = 20;
        emaForm.FriendlyName = "EMA 20";
        form.Series.RemoveAll(s => s.Id == rsi);
        form.Series.Add(new SeriesConfig
        {
            Id = "sma-from-cody", Name = "SMA", FriendlyName = "SMA 50", IndicatorCode = "Sma", Pane = "Main",
            Parameters = { ["lookbackPeriods"] = 50 },
        });

        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.True(outcome.Applied, outcome.Problem);
        Assert.Equal(form.Series.Select(s => s.Id), f.Store.State.ActiveSeries.Select(s => s.Id));
        Assert.Same(candles, f.Store.State.ActiveSeries.Single(s => s.Id == CoreSeriesIds.Candles));
        Assert.Same(drawing, f.Store.State.ActiveSeries.Single(s => s.Id == "drawing-1"));
        Assert.Equal(20d, f.Store.State.ActiveSeries.Single(s => s.Id == ema).Parameters["lookbackPeriods"]);
        Assert.Equal(new[] { ema, "sma-from-cody" }, f.Recomputed);
        Assert.Equal(new[] { "changed EMA 5 to EMA 20", "added SMA 50", $"removed {rsiName}" }, outcome.Differences);
        Assert.Equal($"Cody changed EMA 5 to EMA 20, added SMA 50 and removed {rsiName}.",
            LinkedTabForm.Sentence("Cody", outcome.Differences));
        Assert.False(f.Applier.IsApplying);
    }

    [Fact]
    public async Task A_viewer_tab_never_refuses_what_the_app_does_by_itself()
    {
        var f = Seeded();
        var said = new List<string>();
        f.Bus.Subscribe<AnnouncementEvent>(a => said.Add(a.Message));
        f.Bus.Subscribe<FeedbackRequestEvent>(r => said.Add(r.Message ?? ""));
        f.Store.Dispatch(new SetTabLinkAction(new TabLink(TabLinkRole.SharedViewer, "abc123", "Cody")));

        // The owner's form arrives: another timeframe, another indicator, another scale.
        var form = FormOf(f);
        form.Timeframe = "4h";
        form.IsLogScale = true;
        form.Series.Single(x => x.Id == EmaId(f)).Parameters["lookbackPeriods"] = 20;
        form.Series.Add(new SeriesConfig
        {
            Id = "sma-from-cody", Name = "SMA", FriendlyName = "SMA 50", IndicatorCode = "Sma", Pane = "Main",
            Parameters = { ["lookbackPeriods"] = 50 },
        });
        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));
        Assert.True(outcome.Applied, outcome.Problem);

        // What the app does on a viewer tab with nobody asking: the load that follows a timeframe
        // change reconciles the chart's own series, the indicators recalculate series by series, and
        // live ticks arrive.
        f.Init.InitializeDefaultSeries(ProviderDataShape.Ohlcv, "BTCUSDT");
        foreach (var series in f.Store.State.ActiveSeries.ToList())
            f.Store.Dispatch(new UpdateSeriesDataAction(series.Id, new SeriesDataBuffer { SeriesId = series.Id }));
        for (int i = 0; i < 3; i++) f.Store.Dispatch(new LiveTickObservedAction(DateTime.UtcNow));

        Assert.DoesNotContain(said, m => m.Contains("Read only", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("4h", f.Store.State.Identity.Timeframe);
        Assert.True(f.Store.State.IsLogScale);
        // The owner's indicators and drawings are all there and nothing else was added or lost; the
        // chart's own series (price, volume) may come and go with the data.
        static bool Own(ChartSeries x) => !SeriesManagementService.IsCoreCode(x.Config.IndicatorCode);
        Assert.Equal(form.Series.Where(x => !SeriesManagementService.IsCoreCode(x.IndicatorCode)).Select(x => x.Id).Order(),
            f.Store.State.ActiveSeries.Where(Own).Select(x => x.Id).Order());
    }

    [Fact]
    public async Task Someone_elses_change_is_not_an_undo_step()
    {
        var f = Seeded();
        string? before = f.Undo.NextUndoDescription;
        var form = FormOf(f);
        form.Series.RemoveAll(s => s.Id == RsiId(f));

        await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.Equal(before, f.Undo.NextUndoDescription);
    }

    [Fact]
    public async Task Chart_type_scale_and_upside_down_apply_and_are_said()
    {
        var f = Seeded();
        var form = FormOf(f);
        form.ChartStyle = PriceChartStyle.Line;
        form.IsLogScale = true;
        form.IsPriceInverted = true;

        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.Equal(PriceChartStyle.Line, f.Store.State.ChartStyle);
        Assert.True(f.Store.State.IsLogScale);
        Assert.True(f.Store.State.IsPriceInverted);
        Assert.Equal(new[]
        {
            "changed the chart type to Line",
            "changed the scale to logarithmic",
            "turned the price upside down",
        }, outcome.Differences);
    }

    [Fact]
    public async Task Each_person_keeps_their_own_zoom()
    {
        var f = Seeded();
        var mine = (f.Store.State.ViewportStartIndex, f.Store.State.ViewportLength);
        var form = FormOf(f);
        form.ViewportStartIndex = mine.ViewportStartIndex + 500;
        form.ViewportLength = mine.ViewportLength + 77;

        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.Equal(mine, (f.Store.State.ViewportStartIndex, f.Store.State.ViewportLength));
        Assert.Empty(outcome.Differences);
    }

    [Fact]
    public void Zoom_and_scroll_are_not_a_change_to_say()
    {
        var f = Seeded();
        var before = FormOf(f);
        var after = FormOf(f);
        after.ViewportStartIndex += 500;
        after.ViewportLength += 77;
        after.EarliestBarDate = new DateTime(2020, 1, 1);

        Assert.Empty(LinkedTabForm.Differences(before, after));
    }

    [Fact]
    public async Task A_different_chart_is_opened_through_the_go_bars_load_first()
    {
        var f = Seeded();
        var form = FormOf(f);
        form.Symbol = "ETHUSDT";
        form.Timeframe = "4h";

        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.Equal(1, f.Orchestrator.LoadCalls);
        Assert.Equal("ETHUSDT", f.Store.State.Identity.Symbol);
        Assert.Equal(new[] { "opened ETHUSDT on Kraken, 4 hours" }, outcome.Differences);
    }

    [Fact]
    public async Task A_chart_this_side_cannot_open_applies_nothing_and_says_why()
    {
        var f = Seeded();
        f.Orchestrator.Answer = GoBarLoadOutcomeKind.ProviderNotOffered;
        var series = f.Store.State.ActiveSeries;
        var form = FormOf(f);
        form.Provider = "SomeBroker";
        form.ChartStyle = PriceChartStyle.Line;

        var outcome = await f.Applier.ApplyAsync(LinkedTabForm.Write(form));

        Assert.False(outcome.Applied);
        Assert.Equal("Could not open BTCUSDT on SomeBroker here.", outcome.Problem);
        Assert.Equal(PriceChartStyle.Candles, f.Store.State.ChartStyle);
        Assert.Same(series, f.Store.State.ActiveSeries);
        Assert.False(f.Applier.IsApplying);
    }

    [Fact]
    public async Task The_same_form_twice_changes_nothing_the_second_time()
    {
        var f = Seeded();
        string json = f.Applier.CaptureFront();
        var series = f.Store.State.ActiveSeries;

        var outcome = await f.Applier.ApplyAsync(json);

        Assert.Empty(outcome.Differences);
        Assert.Empty(f.Recomputed);
        Assert.Equal(series.Select(s => s.Id), f.Store.State.ActiveSeries.Select(s => s.Id));
        Assert.All(series, s => Assert.Same(s, f.Store.State.ActiveSeries.Single(x => x.Id == s.Id)));
    }

    [Fact]
    public async Task Applying_says_nothing_about_a_form_that_it_rejects()
    {
        var f = Seeded();
        var outcome = await f.Applier.ApplyAsync("{not json");
        Assert.False(outcome.Applied);
        Assert.Equal("The chart was not readable.", outcome.Problem);
        Assert.Empty(outcome.Differences);
    }

    // ── The sentence ────────────────────────────────────────────────────────────────

    [Fact]
    public void The_sentence_lists_up_to_three_changes_and_counts_more()
    {
        Assert.Null(LinkedTabForm.Sentence("Cody", Array.Empty<string>()));
        Assert.Equal("Cody added SMA 50.", LinkedTabForm.Sentence("Cody", new[] { "added SMA 50" }));
        Assert.Equal("Someone added SMA 50 and removed RSI 7.",
            LinkedTabForm.Sentence(null, new[] { "added SMA 50", "removed RSI 7" }));
        Assert.Equal("Sam made 4 changes. The update log has them all.",
            LinkedTabForm.Sentence("Sam", new[] { "a", "b", "c", "d" }));
        Assert.Equal("Sam added x.", LinkedTabForm.Sentence("Sa‮m", new[] { "added x" }));
    }

    [Fact]
    public void A_moved_drawing_is_said_as_moved()
    {
        var f = Seeded();
        var before = FormOf(f);
        var after = Read(LinkedTabForm.Write(before));
        after.Series.Single(s => s.Id == "drawing-1").Drawing!.AnchorPrice2 = 130;

        Assert.Equal(new[] { "moved Trend 1" }, LinkedTabForm.Differences(Read(LinkedTabForm.Write(before)), after));
    }
}
