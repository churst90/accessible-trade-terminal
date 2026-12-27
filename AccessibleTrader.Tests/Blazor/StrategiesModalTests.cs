// bUnit modal coverage — first real-component test target (post-RCL-extraction).
//
// What changed since the spike: AccessibleTrader.BlazorClient.Components is now
// a Razor Class Library targeting net10.0. The MAUI host references it; the
// test project references it; we can render the actual production component.
// The fixture replica from the spike is deleted — no more drift risk between
// fixture and real.
//
// Recipe (validated):
//   1. Build a TestContext, register stubs for every @inject in the modal +
//      its visible child components.
//   2. Shim every IJSRuntime call BEFORE rendering; call Setup* on the
//      JSInterop strict-mode mock for each unique invocation site.
//   3. Open the modal by calling its public ShowAsync() (mirrors the production
//      path where IEventBus.Subscribe<OpenStrategiesEvent> invokes the same).
//   4. Use [data-testid] selectors when adding new ones; fall back to ARIA
//      role + accessible-name selectors against the existing DOM.
//   5. Verify mock interactions and DOM state.

using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.StrategyLab.Catalogue;
using Bunit;
using NSubstitute;
using DynamicData;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

public class StrategiesModalTests
{
    // ── Stub coordinator (records calls, returns canned results) ─────────
    internal sealed class StubCoordinator : IStrategyModalCoordinator
    {
        public List<string> StartCalls { get; } = new();
        public List<string> StopCalls { get; } = new();
        public List<string> RemoveCalls { get; } = new();
        public List<ActiveStrategy> Active { get; } = new();

        public IEnumerable<ActiveStrategy> ActiveStrategies => Active;

        public StrategyCoordinatorResult StartSpec(string specId)
        {
            StartCalls.Add(specId);
            return StrategyCoordinatorResult.Ok($"Started {specId}");
        }

        public StrategyCoordinatorResult StopSpec(string specId)
        {
            StopCalls.Add(specId);
            return StrategyCoordinatorResult.Ok($"Stopped {specId}");
        }

        public StrategyCoordinatorResult RemoveActive(string instanceId)
        {
            RemoveCalls.Add(instanceId);
            Active.RemoveAll(a => a.InstanceId == instanceId);
            return StrategyCoordinatorResult.Ok("");
        }

        public StrategyCoordinatorResult TogglePause(string instanceId, bool currentlyPaused) =>
            StrategyCoordinatorResult.Ok("");

        public string WarmupMessage = "";
        public string CompileMessage = "";
        public (int RecommendedBars, StrategyCoordinatorResult Result) RecommendedWarmup(string specId) =>
            (0, StrategyCoordinatorResult.Ok(WarmupMessage));

        public Task<(BacktestResult? Result, StrategyCoordinatorResult Status)> RunBacktestAsync(
            string specId, IReadOnlyList<Ohlcv> data, BacktestConfig config, WorkspaceState state) =>
            Task.FromResult<(BacktestResult?, StrategyCoordinatorResult)>(
                (BacktestResult, StrategyCoordinatorResult.Ok("") with { SizedFromNotional = SizedFromNotional }));

        /// <summary>The notional equity a Builder backtest says it sized from; none unless a test sets one.</summary>
        public double? SizedFromNotional { get; set; }

        /// <summary>What a Builder backtest returns; none unless a test sets one.</summary>
        public BacktestResult? BacktestResult { get; set; }

        public Task<StrategyCoordinatorResult> CompileAndAddStrategyAsync(string code, StrategyExecutionMode execMode) =>
            Task.FromResult(StrategyCoordinatorResult.Ok(CompileMessage));
    }

    // ── In-memory IStrategyLibrary backed by a list ──────────────────────
    internal sealed class StubLibrary : IStrategyLibrary
    {
        private readonly List<StrategySpec> _specs;
        public StubLibrary(IEnumerable<StrategySpec>? seeded = null)
            => _specs = seeded?.ToList() ?? new();

        public IReadOnlyList<StrategySpec> All => _specs;
        public StrategySpec? GetById(string id) => _specs.FirstOrDefault(s => s.Id == id);
        public void Upsert(StrategySpec spec)
        {
            _specs.RemoveAll(s => s.Id == spec.Id);
            _specs.Add(spec);
        }
        public void Remove(string id) => _specs.RemoveAll(s => s.Id == id);
        public void Save() { }
        public void Reload() { }
    }

    // ── Outline view over the same library: every spec migrated, as the real library does ──
    private sealed class TempPaths : AccessibleTrader.Core.Services.IPlatformPathService
    {
        public TempPaths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    internal sealed class StubOutlines : IOutlineLibrary
    {
        private readonly StubLibrary _lib;
        public List<string> Removed { get; } = new();
        public StubOutlines(StubLibrary lib) => _lib = lib;
        public List<AccessibleTrader.Core.Strategies.Outline.StrategyOutline> Extra { get; } = new();
        public Dictionary<string, AccessibleTrader.Core.Strategies.Outline.StrategyOutline> Saved { get; } = new();
        public int SaveCalls { get; private set; }
        public IReadOnlyList<AccessibleTrader.Core.Strategies.Outline.StrategyOutline> Outlines =>
            _lib.All.Select(sp => new AccessibleTrader.Core.Strategies.Outline.OutlineMigrator().Migrate(sp))
                .Select(o => Saved.TryGetValue(o.Id, out var kept) ? kept : o)
                .Concat(Extra.Select(o => Saved.TryGetValue(o.Id, out var kept) ? kept : o))
                .Concat(Saved.Values.Where(v => !_lib.All.Any(sp => sp.Id == v.Id) && !Extra.Any(x => x.Id == v.Id)))
                .ToList();
        public AccessibleTrader.Core.Strategies.Outline.StrategyOutline? GetOutlineById(string id) =>
            Outlines.FirstOrDefault(o => o.Id == id);
        public void Upsert(AccessibleTrader.Core.Strategies.Outline.StrategyOutline outline) => Saved[outline.Id] = outline;
        public void RemoveOutline(string id) { Removed.Add(id); _lib.Remove(id); Extra.RemoveAll(o => o.Id == id); Saved.Remove(id); }
        public void Save() => SaveCalls++;
        public void Reload() { }
    }

    // ── Stub workspace store with a static state ─────────────────────────
    internal sealed class StubWorkspaceStore : IWorkspaceStore
    {
        public WorkspaceState State { get; }
        public IObservable<WorkspaceState> StateStream { get; } =
            System.Reactive.Linq.Observable.Empty<WorkspaceState>();
        public IObservable<IChangeSet<Ohlcv, DateTime>> DataStream { get; } =
            System.Reactive.Linq.Observable.Empty<IChangeSet<Ohlcv, DateTime>>();
        public IObservable<IChangeSet<ChartSeries, string>> SeriesStream { get; } =
            System.Reactive.Linq.Observable.Empty<IChangeSet<ChartSeries, string>>();

        public StubWorkspaceStore(WorkspaceState state) => State = state;
        public void Dispatch(WorkspaceAction action) { }
    }

    internal static (TestContext ctx, StubCoordinator coord, StubLibrary lib, StubWorkspaceStore store, IEventBus bus)
        BuildContext(IEnumerable<StrategySpec>? seededLibrary = null, WorkspaceState? state = null,
                     AccessibleTrader.Core.Services.HostMode mode = AccessibleTrader.Core.Services.HostMode.Full)
    {
        var ctx = new TestContext();
        ctx.Services.AddSingleton(new AccessibleTrader.Core.Services.DemoPolicy(mode));
        var coord = new StubCoordinator();
        var lib   = new StubLibrary(seededLibrary);
        var store = new StubWorkspaceStore(state ?? WorkspaceState.Initial);
        // Use the real EventBus so OpenStrategiesEvent flows through to the
        // modal's Subscribe<OpenStrategiesEvent> handler. ShowAsync is private,
        // so the test path mirrors production: publish the open event, the
        // modal's subscription invokes ShowAsync on its own.
        IEventBus bus = new EventBus();

        ctx.Services.AddSingleton<IStrategyModalCoordinator>(coord);
        ctx.Services.AddSingleton<IStrategyLibrary>(lib);
        ctx.Services.AddSingleton<IOutlineLibrary>(new StubOutlines(lib));
        ctx.Services.AddSingleton<IWorkspaceStore>(store);
        ctx.Services.AddSingleton(bus);
        var catalog = NSubstitute.Substitute.For<AccessibleTrader.Core.Services.Strategies.ISignalCatalog>();
        catalog.All.Returns(new List<SignalDescriptor>());
        ctx.Services.AddSingleton(catalog);
        // The Pine tab checks a strategy against the saved libraries it may import.
        var pineStore = new AccessibleTrader.Core.PineScript.Host.PineScriptStore(new TempPaths(TestTemp.NewDir("att-strategies-pine-")));
        ctx.Services.AddSingleton(pineStore);
        ctx.Services.AddSingleton(new AccessibleTrader.Core.PineScript.Host.PineScriptLibrary(
            pineStore, new AccessibleTrader.Core.Services.Indicators.RuntimeIndicatorRegistry(), bus));
        // ...and saves Pine strategies beside them.
        ctx.Services.AddSingleton(new AccessibleTrader.Core.PineScript.Host.PineStrategyLibrary(pineStore));
        // Lab tab (Part: in-app research harness) injects ILabRunner.
        ctx.Services.AddSingleton(NSubstitute.Substitute.For<AccessibleTrader.Core.Services.Strategies.ILabRunner>());
        // The modal calls JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", ...)
        // on first render after Show. Shim here so every test inherits it.
        ctx.JSInterop.SetupVoid("accessibleTrader.focusElement", _ => true).SetVoidResult();
        return (ctx, coord, lib, store, bus);
    }

    /// <summary>
    /// Helper: render the modal then publish OpenStrategiesEvent so the
    /// modal's subscription invokes its private ShowAsync. Mirrors the
    /// production open path (Toolbar button publishes the same event).
    /// </summary>
    internal static IRenderedComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal>
        OpenModal(TestContext ctx, IEventBus bus)
    {
        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal>();
        cut.InvokeAsync(() => bus.Publish(new OpenStrategiesEvent())).GetAwaiter().GetResult();
        return cut;
    }

    internal static StrategySpec PickSeed() =>
        StrategyCatalogue.AllSpecs()
            .First(s => s.Id == StrategyCatalogue.LongV13BlueDotSma200Id);

    /// <summary>
    /// Compiling is refused on the website and the demo (user code would run on the server), so
    /// the Custom Script tab and its panel are not offered there; Full mode (the desktop app) has both.
    /// </summary>
    [Fact]
    public void StrategiesModal_FullMode_ShowsCustomScriptTabAndPanel()
    {
        var (ctx, _, _, _, bus) = BuildContext();

        var cut = OpenModal(ctx, bus);

        Assert.Contains("C#", cut.Find("button#strategies-tab-cs").TextContent);
        Assert.NotEmpty(cut.FindAll("section#strategies-panel-cs"));
    }

    [Theory]
    [InlineData(AccessibleTrader.Core.Services.HostMode.Hosted)]
    public void StrategiesModal_Hosted_HidesCustomScriptTabAndPanel(AccessibleTrader.Core.Services.HostMode mode)
    {
        var (ctx, _, _, _, bus) = BuildContext(mode: mode);

        var cut = OpenModal(ctx, bus);

        Assert.Empty(cut.FindAll("button#strategies-tab-cs"));
        Assert.Empty(cut.FindAll("section#strategies-panel-cs"));
                // The other four tabs are still there.
        Assert.Equal(4, cut.FindAll("[role=tab]").Count);
    }

    /// <summary>End on the last tab, press Right: it wraps to the first, never onto the hidden tab.</summary>
    [Fact]
    public void StrategiesModal_Hosted_ArrowKeysNeverReachTheHiddenCustomTab()
    {
        var (ctx, _, _, _, bus) = BuildContext(mode: AccessibleTrader.Core.Services.HostMode.Hosted);
        var cut = OpenModal(ctx, bus);

        cut.Find("button#strategies-tab-lab").Click();
        cut.Find("[role=tablist]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal("true", cut.Find("button#strategies-tab-builder").GetAttribute("aria-selected"));
    }

    [Fact]
    public async Task RoslynScripting_RefusalMessage_NamesCustomScriptsNotIndicators()
    {
        var svc = new AccessibleTrader.Core.Services.RoslynScriptingService(
            NSubstitute.Substitute.For<AccessibleTrader.Core.Services.Scripting.IScriptWorkerLauncher>(), () => "unused",
            new AccessibleTrader.Core.Services.DemoPolicy(AccessibleTrader.Core.Services.HostMode.Hosted));
        var ex = await Record.ExceptionAsync(() => svc.CompileStrategyAsync("class X {}"));
        Assert.NotNull(ex);
        Assert.Contains("Custom scripts are turned off on this host", ex!.Message);
        Assert.DoesNotContain("indicators", ex.Message);
    }

    /// <summary>
    /// Modal renders nothing until OpenStrategiesEvent fires. Baseline:
    /// confirms the test harness can render the real RCL component.
    /// </summary>
    [Fact]
    public void StrategiesModal_HiddenByDefault_RendersEmpty()
    {
        var (ctx, _, _, _, _) = BuildContext();

        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal>();

        Assert.Equal(string.Empty, cut.Markup.Trim());
    }

    /// <summary>Every saved strategy is one option in the Saved strategies list.</summary>
    [Fact]
    public void StrategiesModal_SavedList_HasOneOptionPerStrategy()
    {
        var seeds = StrategyCatalogue.AllSpecs().Take(3).ToList();
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: seeds);

        var cut = OpenModal(ctx, bus);

        Assert.Equal(3, cut.FindAll("#strategies-saved-list [role=option]").Count);
        var stops = cut.FindAll("#strategies-saved-list [role=option]").Where(o => o.GetAttribute("tabindex") == "0").ToList();
        Assert.Single(stops);
    }

    /// <summary>
    /// INVERTED 2026-08-01. This test used to assert that a recommendation banner appeared for a
    /// known symbol. That banner is gone: the terminal no longer picks a strategy for the user, and
    /// the picker behind it returned a Cipher-B variant on every branch — the component this
    /// project's own research falsified. The test now guards the opposite, so the banner cannot
    /// return without a deliberate decision.
    /// </summary>
    [Fact]
    public void StrategiesModal_ShowsNoRecommendationBanner_EvenForAKnownSymbol()
    {
        var seeds = new[] { PickSeed() };
        var state = WorkspaceState.Initial with
        {
            Identity = WorkspaceState.Initial.Identity with
            {
                Symbol = "BTC/USDT",
                Timeframe = "1d",
            },
            Data = TimeSeriesBuffer<Ohlcv>.Empty,
        };
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: seeds, state: state);

        var cut = OpenModal(ctx, bus);

        var paragraphs = cut.FindAll("p");
        Assert.DoesNotContain(paragraphs, p =>
            p.TextContent.Contains("recommended", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// With no symbol in the workspace, the recommendation banner is
    /// suppressed (its render condition requires a non-empty symbol).
    /// </summary>
    [Fact]
    public void StrategiesModal_NoSymbol_SuppressesRecommendation()
    {
        var seeds = new[] { PickSeed() };
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: seeds);

        var cut = OpenModal(ctx, bus);

        var paragraphs = cut.FindAll("p");
        Assert.DoesNotContain(paragraphs, p =>
            p.TextContent.Contains("recommended v23 long", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The empty library is now the SHIPPING state, not an edge case — nothing is seeded on first
    /// launch. So the empty state has to do real work: name the situation, explain that it is
    /// intentional, and give both routes out (build one, or import a file). A bare "nothing here"
    /// leaves a first-run user with no idea what to do.
    /// </summary>
    [Fact]
    public void StrategiesModal_EmptyLibrary_ExplainsItselfAndOffersImport()
    {
        var (ctx, _, _, _, bus) = BuildContext();

        var cut = OpenModal(ctx, bus);

        Assert.Contains("no saved strategies", cut.Find("#strategies-empty").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Import a strategy file", cut.Markup);
    }

    /// <summary>
    /// The import form is the documented way into the library, so it is present in both states —
    /// an empty library and a populated one — with a labelled file input and a paste box.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StrategiesModal_ImportForm_IsAlwaysAvailable(bool librarySeeded)
    {
        var (ctx, _, _, _, bus) = BuildContext(
            seededLibrary: librarySeeded ? new[] { PickSeed() } : null);

        var cut = OpenModal(ctx, bus);

        Assert.NotNull(cut.Find("#strategy-import-file"));
        Assert.NotNull(cut.Find("#strategy-import-paste"));
        Assert.Contains("never overwrites a strategy you already have", cut.Markup);
    }

    /// <summary>
    /// The import form, driven end to end: paste a bundle, press Import, and the strategy is in
    /// the library with its evidence intact and the outcome in a plain paragraph (it is spoken through the speech event).
    /// </summary>
    [Fact]
    public void StrategiesModal_PastingABundleAndPressingImport_AddsTheStrategy()
    {
        var (ctx, _, lib, _, bus) = BuildContext();
        var incoming = PickSeed() with
        {
            Id = "import.me",
            Name = "Imported spec",
            Provenance = new StrategyProvenance(
                StrategyEvidenceLevel.WalkForward, "BTC daily", "walk-forward", "held up in both halves"),
        };
        string json = StrategyBundleService.Write(
            new[] { incoming }, "test", "test-cat", new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));

        var cut = OpenModal(ctx, bus);
        cut.Find("#strategy-import-paste").Change(json);
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Import").Click();

        // WaitForAssertion: Import runs an async handler, so both the library write and
        // the status re-render settle after Click() returns. Asserting synchronously
        // passed on a fast box and failed on a starved CI runner (observed 2026-08-24 —
        // "Assert.Single() Failure: The collection was empty", i.e. the handler had not
        // run at all yet). Same treatment AlertsModalTests already applies.
        cut.WaitForAssertion(() =>
        {
            var saved = Assert.Single(lib.All);
            Assert.Equal("Imported spec", saved.Name);
            Assert.Equal(StrategyEvidenceLevel.WalkForward, saved.Provenance!.Evidence);

            Assert.Contains("1 strategy imported", cut.Find("#strategies-import-status").TextContent);
        });
    }

    /// <summary>
    /// A bad paste is an ordinary event — an announced message, an untouched library, no crash.
    /// </summary>
    [Fact]
    public void StrategiesModal_ImportingRubbish_SaysSoAndChangesNothing()
    {
        var existing = PickSeed();
        var (ctx, _, lib, _, bus) = BuildContext(seededLibrary: new[] { existing });

        var cut = OpenModal(ctx, bus);
        cut.Find("#strategy-import-paste").Change("this is not a strategy file");
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Import").Click();

        // Same async-settle reason as the successful-import test above: the refusal is
        // announced from an async handler, so the [role=status] region is empty at the
        // instant Click() returns on a slow runner.
        cut.WaitForAssertion(() =>
        {
            Assert.Single(lib.All);
            Assert.Contains("Import failed", cut.Find("#strategies-import-status").TextContent);
        });
    }

    /// <summary>
    /// Every selected strategy states its evidence, including "Not recorded" for a user-built spec.
    /// A table where tested and untested strategies look identical is the implied endorsement
    /// the 2026-08-01 split removed, just in a quieter form.
    /// </summary>
    [Fact]
    public void StrategiesModal_SelectedStrategy_StatesItsEvidence()
    {
        var tested = PickSeed() with
        {
            Id = "test.tested",
            Provenance = new StrategyProvenance(
                StrategyEvidenceLevel.Falsified, "BTC daily", "walk-forward",
                "tested and it did not work"),
        };
        var userBuilt = PickSeed() with { Id = "test.user-built", Provenance = null };
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: new[] { tested, userBuilt });

        var cut = OpenModal(ctx, bus);
        cut.Find("#strategies-option-test\\.tested").Click();
        Assert.Contains("Falsified", cut.Find("#strategies-evidence").TextContent);
        cut.Find("#strategies-option-test\\.user-built").Click();
        Assert.Contains("Not recorded", cut.Find("#strategies-evidence").TextContent);
    }

    // ── Window behaviour ─────────────────────────────────────────────────

    internal static IReadOnlyList<string> Spoken(IEventBus bus, out List<string> sink)
    {
        var list = new List<string>();
        bus.Subscribe<FeedbackRequestEvent>(e => { lock (list) list.Add(e.Message ?? ""); });
        sink = list;
        return list;
    }

    /// <summary>A strategy the outline could not take must still be listed, say why, and not vanish.</summary>
    [Fact]
    public void StrategiesModal_NotMigratedStrategy_IsListedAndSaysWhy()
    {
        var (ctx, _, _, _, bus) = BuildContext();
        var outlines = (StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>();
        outlines.Extra.Add(AccessibleTrader.Core.Strategies.Outline.OutlineMigrator.NotMigrated(
            "old.one", "Old one", "", "a rule the outline has no sentence for", "{}"));

        var cut = OpenModal(ctx, bus);

        var option = cut.Find("[role=option]");
        Assert.Contains("not migrated", option.TextContent);
        option.Click();
        var why = cut.Find("#strategies-not-migrated").TextContent;
        Assert.Contains("a rule the outline has no sentence for", why);
    }

    /// <summary>Starting a strategy that places orders by itself takes two presses, with Cancel first.</summary>
    [Fact]
    public void StrategiesModal_StartingAnAutoStrategy_AsksFirst()
    {
        var auto = PickSeed() with { Id = "auto.one", Name = "Auto one", ExecutionMode = StrategyExecutionMode.Auto };
        var (ctx, coord, _, _, bus) = BuildContext(seededLibrary: new[] { auto });
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-start").Click();

        Assert.Empty(coord.StartCalls);
        Assert.Contains("real orders", cut.Find("#strategies-auto-question").TextContent);
        cut.Find("#strategies-auto-confirm").Click();
        Assert.Equal(new[] { "auto.one" }, coord.StartCalls);
    }

    [Fact]
    public void StrategiesModal_StartingASuggestionStrategy_NeedsNoQuestion()
    {
        var sug = PickSeed() with { Id = "sug.one", ExecutionMode = StrategyExecutionMode.Suggestion };
        var (ctx, coord, _, _, bus) = BuildContext(seededLibrary: new[] { sug });
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-start").Click();

        Assert.Equal(new[] { "sug.one" }, coord.StartCalls);
        Assert.Empty(cut.FindAll("#strategies-auto-question"));
    }

    /// <summary>Delete asks inline, Cancel keeps it, and the question is not a native disabled anything.</summary>
    [Fact]
    public void StrategiesModal_Delete_AsksFirstAndCancelKeepsTheStrategy()
    {
        var (ctx, _, lib, _, bus) = BuildContext(seededLibrary: new[] { PickSeed() });
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-delete").Click();
        Assert.Single(lib.All);
        cut.Find("#strategies-delete-cancel").Click();
        Assert.Single(lib.All);
        Assert.Empty(cut.FindAll("#strategies-delete-question"));

        cut.Find("#strategies-delete").Click();
        cut.Find("#strategies-delete-confirm").Click();
        Assert.Empty(lib.All);
    }

    /// <summary>An outline the old spec cannot hold (two entries) has no spec view; the window must still start it.</summary>
    private static AccessibleTrader.Core.Strategies.Outline.StrategyOutline OutlineOnly(string id = "only.two", bool noEntries = false)
    {
        var o = new AccessibleTrader.Core.Strategies.Outline.OutlineMigrator().Migrate(PickSeed() with { Id = id, Name = "Only two" });
        return o with
        {
            Entries = noEntries ? Array.Empty<AccessibleTrader.Core.Strategies.Outline.OutlineEntry>()
                                : new[] { o.Entries[0], o.Entries[0] with { Number = 2 } },
        };
    }

    [Fact]
    public void StrategiesModal_StartingAnOutlineWithNoSpecView_GoesToTheCoordinator()
    {
        var (ctx, coord, lib, _, bus) = BuildContext();
        ((StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>()).Extra.Add(OutlineOnly());
        Assert.Null(lib.GetById("only.two"));
        var cut = OpenModal(ctx, bus);
        Spoken(bus, out var said);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-start").Click();

        Assert.Equal(new[] { "only.two" }, coord.StartCalls);
        Assert.DoesNotContain(said, m => m.Contains("no runnable form"));
    }

    /// <summary>The Auto question reads the outline's own mode when there is no spec to read it from.</summary>
    [Fact]
    public void StrategiesModal_StartingAnAutoOutlineWithNoSpecView_AsksFirst()
    {
        var (ctx, coord, _, _, bus) = BuildContext();
        var o = OutlineOnly();
        ((StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>()).Extra.Add(
            o with { Properties = o.Properties with { ExecutionMode = StrategyExecutionMode.Auto } });
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-start").Click();

        Assert.Empty(coord.StartCalls);
        Assert.Contains("real orders", cut.Find("#strategies-auto-question").TextContent);
    }

    [Fact]
    public void StrategiesModal_AnOutlineWithNoSpecViewThatIsRunning_OffersStopAndStopsIt()
    {
        var (ctx, coord, _, _, bus) = BuildContext();
        ((StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>()).Extra.Add(OutlineOnly());
        var running = NSubstitute.Substitute.For<AccessibleTrader.Sdk.Strategies.ITradingStrategy>();
        running.Id.Returns("only.two");
        running.Name.Returns("Only two");
        running.GetMetrics().Returns(new StrategyMetrics(0, 0, 0, 0, 0, 0));
        coord.Active.Add(new ActiveStrategy("inst-1", running, new Dictionary<string, object>(),
            StrategyExecutionMode.Suggestion, false, null, "only.two"));
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        // The Running tab lists it too.
        Assert.Contains("Only two", cut.Find("#strategies-panel-running").TextContent);
        Assert.Equal("Stop", cut.Find("#strategies-start").TextContent.Trim());
        cut.Find("#strategies-start").Click();

        Assert.Equal(new[] { "only.two" }, coord.StopCalls);
        Assert.Empty(coord.StartCalls);
    }

    [Fact]
    public void StrategiesModal_AnOutlineTheFactoryRefuses_SaysSoInPlainWords()
    {
        var (ctx, coord, _, _, bus) = BuildContext();
        ((StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>()).Extra.Add(OutlineOnly(noEntries: true));
        var cut = OpenModal(ctx, bus);
        Spoken(bus, out var said);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-start").Click();

        Assert.Empty(coord.StartCalls);
        Assert.Contains(said, m => m.Contains("cannot be run"));
        Assert.DoesNotContain(said, m => m.Contains("no runnable form"));
    }

    [Fact]
    public void StrategiesModal_BacktestOfAnOutlineWithNoSpecView_IsNotRefusedForWantOfARunnableForm()
    {
        var (ctx, _, _, _, bus) = BuildContext();
        ((StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>()).Extra.Add(OutlineOnly());
        var cut = OpenModal(ctx, bus);
        Spoken(bus, out var said);
        cut.Find("[role=option]").Click();

        cut.Find("#strategies-run-backtest").Click();

        // No chart is open in this test, so the only refusal left is the one about the chart.
        Assert.Contains(said, m => m.Contains("Open a chart first."));
        Assert.DoesNotContain(said, m => m.Contains("no runnable form"));
    }

    /// <summary>With nothing chosen, Start refuses out loud with the reason instead of vanishing.</summary>
    [Fact]
    public void StrategiesModal_StartWithNothingChosen_SaysWhy()
    {
        var (ctx, coord, _, _, bus) = BuildContext(seededLibrary: new[] { PickSeed() });
        var cut = OpenModal(ctx, bus);
        Spoken(bus, out var said);

        var start = cut.Find("#strategies-start");
        Assert.Equal("true", start.GetAttribute("aria-disabled"));
        Assert.Null(start.GetAttribute("disabled"));
        start.Click();

        Assert.Empty(coord.StartCalls);
        Assert.Contains(said, m => m.Contains("Choose a strategy first."));
    }

    [Fact]
    public void StrategiesModal_ArrowDownInTheList_MovesTheSelectionAndTheOneTabStop()
    {
        var seeds = StrategyCatalogue.AllSpecs().Take(3).ToList();
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: seeds);
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        cut.Find("[role=listbox]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowDown" });

        var opts = cut.FindAll("[role=option]");
        Assert.Equal("true", opts[1].GetAttribute("aria-selected"));
        Assert.Equal("0", opts[1].GetAttribute("tabindex"));
        Assert.Equal("-1", opts[0].GetAttribute("tabindex"));
    }

    // Review 2026-12-26: with nothing chosen yet (the window just opened), Down went to the second
    // strategy, because "not found" read as the first one's index, and Enter chose nothing.
    [Fact]
    public void StrategiesModal_WithNothingChosen_DownAndEnterChooseTheFirst()
    {
        var seeds = StrategyCatalogue.AllSpecs().Take(3).ToList();
        foreach (var key in new[] { "ArrowDown", "Enter", " " })
        {
            var (ctx, _, _, _, bus) = BuildContext(seededLibrary: seeds);
            var cut = OpenModal(ctx, bus);
            cut.Find("[role=listbox]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = key });
            Assert.Equal("true", cut.FindAll("[role=option]")[0].GetAttribute("aria-selected"));
        }
    }

    /// <summary>The window markup holds no native disabled, no live regions and a named tablist.</summary>
    [Fact]
    public void StrategiesModal_Markup_HasNoNativeDisabledNoLiveRegionAndNamedTablist()
    {
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: new[] { PickSeed() });
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();

        Assert.Empty(cut.FindAll("[disabled]"));
        Assert.Empty(cut.FindAll("[aria-live],[role=status],[role=alert]"));
        Assert.Equal("Strategy kinds", cut.Find("[role=tablist]").GetAttribute("aria-label"));
        foreach (var tab in cut.FindAll("[role=tab]"))
            Assert.NotNull(tab.GetAttribute("tabindex"));
        Assert.Empty(cut.FindAll("[aria-activedescendant],[role=combobox]"));
    }

    [Fact]
    public async Task StrategiesModal_Escape_ClosesTheWindow_AndAQuestionFirst()
    {
        var (ctx, _, _, _, bus) = BuildContext(seededLibrary: new[] { PickSeed() });
        var cut = OpenModal(ctx, bus);
        cut.Find("[role=option]").Click();
        cut.Find("#strategies-delete").Click();

        await cut.InvokeAsync(() => bus.Publish(new CloseTopModalEvent("Strategies")));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#strategies-delete-question")));
        Assert.NotEmpty(cut.FindAll("[role=dialog]"));

        await cut.InvokeAsync(() => bus.Publish(new CloseTopModalEvent("Strategies")));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=dialog]")));
    }
}
