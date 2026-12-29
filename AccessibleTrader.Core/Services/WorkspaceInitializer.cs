using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Core.Services.Indicators;

namespace AccessibleTrader.Core.Services
{
    public interface IWorkspaceInitializer
    {
        /// <summary>
        /// Reconciles the active tab's core series stack to match the provider's data shape.
        /// Seeded set varies by <paramref name="dataShape"/>:
        ///   • Ohlcv (default) → Candles + Volume + Price (the historical price-chart stack)
        ///   • SingleValueLine → Price only (a single Line component for analytics metrics)
        ///
        /// On a shape change (e.g. switching from a trading provider to an analytics one),
        /// ALL non-core series — user-added indicators AND drawings — are stripped so the
        /// new tab reflects the new mode cleanly. Same-shape reloads are idempotent and
        /// preserve user content. The caller should capture the desired label via
        /// <see cref="IMarketDataProvider.GetSymbolDisplayName"/> and pass it through so
        /// the Price series gets a human-readable FriendlyName on analytics tabs.
        /// </summary>
        /// <param name="dataShape">The NEW provider's declared data shape.</param>
        /// <param name="symbolDisplayName">Human-readable label for the active symbol
        /// (e.g. "Fear &amp; Greed Index"). Empty string falls back to generic naming.</param>
        /// <param name="renderHints">Optional per-symbol render/sonification hints from
        /// the provider. When non-null, applied to the Price series on SingleValueLine
        /// loads: range clamp, reference levels, display type, speech template, color.
        /// Null means "use defaults" — OHLCV and unbounded analytics metrics pass null.</param>
        void InitializeDefaultSeries(ProviderDataShape dataShape = ProviderDataShape.Ohlcv, string symbolDisplayName = "", SymbolRenderHints? renderHints = null);

        /// <summary>
        /// Restores a full workspace from a saved profile configuration.
        /// Rebuilds all tabs' series through the factory so current metadata
        /// defaults (waveforms, colors, envelope types) are always applied.
        /// </summary>
        void RestoreWorkspace(WorkspaceConfiguration config);

        /// <summary>
        /// Opens a saved workspace's tabs AFTER the tabs already open, closing nothing (Load's
        /// "Open as new tabs", Cody 2026-11-05). Its strategies are added to the ones running; one
        /// already running on the same chart is not started twice. A lone empty tab (a fresh
        /// start) is filled rather than left blank beside them. The saved active tab is the one
        /// in front afterwards.
        /// </summary>
        void AppendWorkspace(WorkspaceConfiguration config);

        /// <summary>
        /// Replaces this chart's indicators with <paramref name="template"/>'s: the non-core,
        /// non-drawing indicators go, the template's are restored through the workspace path
        /// with fresh ids, and the pane heights come with them. Symbol, timeframe, drawings,
        /// alerts and orders are untouched, and the applied indicators compute on the data
        /// already loaded. The whole change is one undo entry labelled
        /// "Apply indicator template {name}". Returns how many indicators went on — fewer than
        /// the template holds when a retired one was skipped.
        /// </summary>
        int ApplyIndicatorTemplate(IndicatorTemplate template, string name);

        /// <summary>
        /// Someone else's change to a linked tab (a shared chart or remote assistance), applied to
        /// the tab in front: chart type, scale, upside down, series and pane heights. The chart
        /// itself (symbol, provider, timeframe) is loaded first by the caller. Returns the ids of
        /// the series that are new or rebuilt, whose values still have to be worked out.
        /// </summary>
        IReadOnlyList<string> ApplyLinkedForm(TabConfiguration form) => Array.Empty<string>();

        /// <summary>
        /// What the last <see cref="RestoreWorkspace"/> left off the chart and why, as one
        /// sentence for whoever announces the load — or null when it left nothing off. Today
        /// that is an indicator that was REMOVED from the app (<see cref="Indicators.RetiredIndicators"/>):
        /// the saved chart still names it, and dropping it without a word would leave a user who
        /// cannot see the chart believing it is still there. The caller appends this to its own
        /// "resumed" / "loaded" sentence, so it is said once and nothing interrupts it.
        /// </summary>
        string? LastRestoreNotice => null;
    }

    public class WorkspaceInitializer : IWorkspaceInitializer
    {
        private readonly ISeriesManagementService _seriesService;
        private readonly IWorkspaceStore _store;
        private readonly IIndicatorService _indicatorService;

        // Optional (null in lightweight tests): the strategy-restore collaborators.
        private readonly Sdk.Strategies.IStrategyEngine? _strategyEngine;
        private readonly Strategies.IConfigurableStrategyFactory? _strategyFactory;
        private readonly Strategies.IStrategyLibrary? _strategyLibrary;
        private readonly Accessibility.IChartUndoStack? _undo;

        // Optional: set on the hosted head only. A guest's restore opens at most GuestTabLimit.MaxOwnTabs tabs.
        private readonly VisitorSession? _visitor;

        /// <summary>What the current restore left out for a guest, said with the rest of the notice.</summary>
        private string? _trimNote;

        /// <summary>The retired indicator codes the current restore skipped, for
        /// <see cref="LastRestoreNotice"/>.</summary>
        private readonly List<string> _retiredSkipped = new();

        /// <inheritdoc/>
        public string? LastRestoreNotice { get; private set; }

        public WorkspaceInitializer(
            ISeriesManagementService seriesService,
            IWorkspaceStore store,
            IIndicatorService indicatorService,
            Sdk.Strategies.IStrategyEngine? strategyEngine = null,
            Strategies.IConfigurableStrategyFactory? strategyFactory = null,
            Strategies.IStrategyLibrary? strategyLibrary = null,
            Accessibility.IChartUndoStack? undo = null,
            VisitorSession? visitor = null)
        {
            _visitor = visitor;
            _seriesService = seriesService;
            _store = store;
            _indicatorService = indicatorService;
            _strategyEngine = strategyEngine;
            _strategyFactory = strategyFactory;
            _strategyLibrary = strategyLibrary;
            _undo = undo;
        }

        /// <summary>
        /// The three "core" series ids that make up the provider-owned stack. Everything
        /// else (EMAs, RSIs, drawings, cross-series indicators) is considered user-owned
        /// and survives provider switches. This list is the authoritative definition of
        /// "what the provider dictates" — <see cref="ResolveDesiredCoreStack"/> picks a
        /// subset based on the provider's declared shape and the reconciler removes any
        /// core series that aren't in the desired subset.
        /// </summary>
        private static readonly string[] CoreStackIds =
        {
            CoreSeriesIds.Candles,
            CoreSeriesIds.Volume,
            CoreSeriesIds.Price,
        };

        /// <summary>Whether a series is one of the provider-owned core stack (Candles, Volume,
        /// Price) rather than something the user put on the chart. The resume announcement
        /// counts "your indicators" by this, so it and the reconciler share one definition.</summary>
        internal static bool IsCoreStackSeries(string seriesId) => CoreStackIds.Contains(seriesId);

        /// <summary>
        /// Returns the core series ids that should exist on the chart for a given provider
        /// data shape, plus the id that should become the primary/focused series. This is
        /// the single source of truth for "what does this provider produce?" — called by
        /// both the fresh-load path (InitializeDefaultSeries) and the workspace-restore
        /// path so both routes make identical decisions.
        /// </summary>
        /// <param name="dataShape">The provider's declared data shape.</param>
        /// <returns>
        /// A tuple containing the desired core series ids in seed order and the id that
        /// should be set as <see cref="WorkspaceState.PrimarySeriesId"/>.
        /// </returns>
        public static (string[] Desired, string PrimaryId) ResolveDesiredCoreStack(ProviderDataShape dataShape)
        {
            return dataShape switch
            {
                // Single-value analytics providers (FRED, CoinGecko, CoinMetrics,
                // AlternativeMe FNG, Glassnode, OKX funding, Binance Derivatives, etc.)
                // have no candles and no volume — only a one-point-per-bar scalar series.
                // Seeding Candles/Volume for these produced the "three series showing the
                // same value" bug users reported after Phase 4: the guards let stale OHLCV
                // series survive a provider switch and the sync path happily re-populated
                // them against the new scalar buffer.
                ProviderDataShape.SingleValueLine => (
                    new[] { CoreSeriesIds.Price },
                    CoreSeriesIds.Price),

                // Default: a real OHLCV market data provider (exchange spot, perps, etc.)
                // gets the full Candles + Volume + Price stack with Candles as primary.
                _ => (
                    new[] { CoreSeriesIds.Candles, CoreSeriesIds.Volume, CoreSeriesIds.Price },
                    CoreSeriesIds.Candles),
            };
        }

        public void InitializeDefaultSeries(ProviderDataShape dataShape = ProviderDataShape.Ohlcv, string symbolDisplayName = "", SymbolRenderHints? renderHints = null)
        {
            // Provider-shape-driven reconciliation. Called on every chart load. Must be
            // idempotent (same shape twice = no-op) and must morph the core stack on a
            // shape change without clobbering user content that still makes sense.
            //
            // Rules by scenario:
            //
            //   (1) Same shape, same or different symbol (e.g. Bitstamp BTC → Bitstamp ETH,
            //       or Bitstamp → Binance both OHLCV):
            //       → Core stack already matches → no series mutations.
            //       → User-added EMAs/RSI/drawings stay put. Only the data buffer swaps.
            //
            //   (2) Shape change (OHLCV → SingleValueLine, or vice versa):
            //       → Strip ALL non-core series (user indicators + drawings). They belong
            //         to the old mode; they don't make sense on the new one. The caller
            //         (Toolbar.LoadChart) should have already warned the user and offered
            //         the "Open in New Tab" alternative.
            //       → Swap the core stack to match the new shape's desired set.
            //       → Update PrimarySeriesId + focus.
            //
            //   (3) First load on a blank tab:
            //       → ActiveSeries is empty → steps (2)'s logic runs trivially and seeds
            //         the full core stack for the new shape.
            //
            // The shape-change detection reads state.CurrentDataShape (set by the previous
            // SetProviderContextAction dispatch — defaults to Ohlcv for fresh tabs, which
            // means the very first analytics load on a fresh tab correctly triggers no
            // "strip" pass but still seeds only Price).

            var oldShape = _store.State.CurrentDataShape;
            bool shapeChanged = oldShape != dataShape && _store.State.ActiveSeries.Count > 0;

            var (desired, primaryId) = ResolveDesiredCoreStack(dataShape);
            var desiredSet = new HashSet<string>(desired, StringComparer.Ordinal);

            // 1. If the shape changed, strip EVERYTHING — non-core series (user indicators
            //    and drawings) AND core series (Candles/Volume/Price). Stripping core too is
            //    deliberate: we observed a bug where preserving the Price series across an
            //    analytics ↔ trading transition left stale data buffers (1 bar from FNG)
            //    that the UpdateData sync couldn't reconcile cleanly with a fresh 200-bar
            //    OHLCV buffer, causing Volume and Price to render only the first/last bar.
            //    Re-creating Price fresh sidesteps the entire class of buffer-state-leak
            //    bugs that come from reusing series instances across different shapes.
            //    Same-shape reloads (Bitstamp BTC → Bitstamp ETH) skip this whole branch
            //    so user indicators are preserved as before.
            if (shapeChanged)
            {
                var allIdsToRemove = _store.State.ActiveSeries
                    .Select(s => s.Id)
                    .ToList();

                foreach (var id in allIdsToRemove)
                    _store.Dispatch(new RemoveSeriesAction(id));
            }
            else
            {
                // Same-shape path: still strip core series that don't belong to the new
                // shape (defensive — in practice this is a no-op when shape is unchanged,
                // but the check is cheap and protects against edge cases like a tab that
                // somehow ended up with a mismatched core stack from save/load migration).
                var toRemove = _store.State.ActiveSeries
                    .Where(s => CoreStackIds.Contains(s.Id) && !desiredSet.Contains(s.Id))
                    .Select(s => s.Id)
                    .ToList();

                foreach (var id in toRemove)
                    _store.Dispatch(new RemoveSeriesAction(id));
            }

            // 3. Add any desired core series that are missing. Metadata lookup cached
            //    per call to avoid scanning the indicator list more than once.
            var allMeta = _indicatorService.GetAvailableIndicators();
            IndicatorMetadata? MetaFor(string code) =>
                allMeta.FirstOrDefault(m => m.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

            foreach (var id in desired)
            {
                if (_store.State.ActiveSeries.Any(s => s.Id == id)) continue;

                IndicatorMetadata? meta = id switch
                {
                    CoreSeriesIds.Candles => MetaFor("CANDLES"),
                    CoreSeriesIds.Volume  => MetaFor("VOLUME"),
                    CoreSeriesIds.Price   => MetaFor("PRICE"),
                    _                      => null,
                };
                if (meta != null) _seriesService.RegisterSeriesFromMetadata(meta);
            }

            // 3b. Nothing else. A new chart is Candles, Volume and Price (Cody, 2026-11-04: "just
            //     the default series should be on a new chart, that's it"). The Settings switch
            //     that seeded Market Structure here (off by default since 2026-09-05) was removed;
            //     it is an indicator like any other, added from the indicator list.

            // 4. On SingleValueLine providers, relabel the Price series with the symbol
            //    display name (e.g. "Fear & Greed Index"). For OHLCV we leave the Candles
            //    series with its metadata-derived name ("Candles") — the bar value speech
            //    already includes the symbol elsewhere via the title bar, and relabeling
            //    Candles → "BTC/USDT" would redundantly echo it. We DO reset the Price
            //    series's name on OHLCV transitions in case it was previously labeled with
            //    an analytics symbol (otherwise speech would say "Fear & Greed Index" while
            //    actually navigating Bitstamp BTC/USDT data).
            if (dataShape == ProviderDataShape.SingleValueLine && !string.IsNullOrWhiteSpace(symbolDisplayName))
            {
                ApplyPriceSeriesLabel(symbolDisplayName);
                // Q3: apply per-symbol render hints to the Price series if the provider
                // supplied them. The hint-application mutates Config fields and dispatches
                // UpdateSeriesAction to propagate the changes through the store.
                if (renderHints != null)
                    ApplyRenderHints(renderHints);
            }
            else if (dataShape == ProviderDataShape.Ohlcv)
            {
                // Reset Price series to its metadata default ("Price") if it carried an
                // analytics label across a previous shape transition. With the Phase 6
                // strip-all-on-shape-change rule above, this branch is technically dead
                // because Price gets recreated fresh on every shape change — but the
                // defensive reset costs nothing and keeps the contract explicit.
                ApplyPriceSeriesLabel("Price");
            }

            // 5. Atomically update shape + display name on state. This also triggers the
            //    UI re-render that hides/shows trading-only controls based on shape.
            _store.Dispatch(new SetProviderContextAction(dataShape, symbolDisplayName));

            // 6. Set PrimarySeriesId + focus. Reducer picks the body component on Candles
            //    via GetDefaultComponentIndex so wick-body-wick nav starts centered.
            _store.Dispatch(new SetPrimarySeriesIdAction(primaryId));
            _store.Dispatch(new SelectSeriesAction(primaryId));
            _store.Dispatch(new SetInteractionContextAction(InteractionContext.Series));
        }

        /// <summary>
        /// Rewrites the Price series' machine name (<see cref="SeriesConfig.Name"/>),
        /// friendly name, and its single line component's DisplayName to
        /// <paramref name="label"/>. The series id stays <see cref="CoreSeriesIds.Price"/>
        /// so lookups keep working. Used for analytics tabs so speech reads "Fear and Greed
        /// Index, 47" instead of "Price, 47".
        ///
        /// IMPORTANT: speech uses <c>ChartSeries.Name</c> which is <c>Config.Name</c> (NOT
        /// FriendlyName — see NavigationFeedbackManager.cs:176). Setting only FriendlyName
        /// silently fails for the speech path. Both fields are set here so render-side
        /// (FriendlyName) and speech-side (Name) stay in sync.
        ///
        /// Uses UpdateSeriesAction with an in-place mutation because the existing series
        /// architecture treats FriendlyName/Name/DisplayName as mutable metadata rather
        /// than part of the reducer-managed immutable state.
        /// </summary>
        private void ApplyPriceSeriesLabel(string label)
        {
            var price = _store.State.ActiveSeries.FirstOrDefault(s => s.Id == CoreSeriesIds.Price);
            if (price == null) return;

            price.Config.Name = label;          // ← what NavigationFeedbackManager reads for speech
            price.Config.FriendlyName = label;  // ← what render/UI labels show
            var line = price.Components.FirstOrDefault();
            if (line != null) line.DisplayName = label;

            // Trigger a re-render/speech refresh by dispatching an UpdateSeriesAction
            // with the (now-mutated) list — the reducer swaps ActiveSeries wholesale so
            // components observing state see the label change.
            _store.Dispatch(new UpdateSeriesAction(_store.State.ActiveSeries));
        }

        /// <summary>
        /// Applies a <see cref="SymbolRenderHints"/> bundle to the Price series. Called on
        /// SingleValueLine loads when the provider supplied hints. Each non-null field is
        /// copied to the corresponding config location:
        ///
        ///   • RangeMin/RangeMax    → <see cref="SeriesConfig.RangeMin"/> / RangeMax
        ///                            (ViewportRangeCalculator clamps main pane to these)
        ///   • ReferenceLevels      → converted to LevelConfig and appended to Config.Levels
        ///                            (ViewportRangeCalculator expands main range to include
        ///                            them; AudioZoneHelper maps "Overbought"/"Oversold"
        ///                            names to OB/OS sonification behavior)
        ///   • DisplayType          → component.DisplayType (Oscillator routes through the
        ///                            oscillator audio profile)
        ///   • SpeechTemplate       → component.SpeechTemplate (used by SpeechFormatter for
        ///                            the value readout — supports {name}/{value}/{zone})
        ///   • ColorHex             → component.ColorHex (line color override)
        ///
        /// Existing reference levels (there shouldn't be any on a fresh Price series, but
        /// the reconciler's strip-all-on-shape-change rule guarantees it) are cleared first
        /// so repeated loads don't accumulate duplicates.
        /// </summary>
        private void ApplyRenderHints(SymbolRenderHints hints)
        {
            var price = _store.State.ActiveSeries.FirstOrDefault(s => s.Id == CoreSeriesIds.Price);
            if (price == null) return;

            // Range clamp — consumed by ViewportRangeCalculator.
            if (hints.RangeMin.HasValue) price.Config.RangeMin = hints.RangeMin;
            if (hints.RangeMax.HasValue) price.Config.RangeMax = hints.RangeMax;

            // Reference levels — clear any stale and add fresh. Convert from the immutable
            // LevelDescriptor record to mutable LevelConfig so users can toggle them in
            // the Properties modal without the hint being re-applied. The conversion is the
            // one indicator levels use: until 2026-12-19 this copied its own list of fields and
            // left out AboveLabel and BelowLabel, so a data plugin's zone names ("extreme
            // fear", "greed") never reached the {zone} token or the crossing speech.
            if (hints.ReferenceLevels != null && hints.ReferenceLevels.Count > 0)
            {
                price.Config.Levels.Clear();
                foreach (var lvl in hints.ReferenceLevels)
                    price.Config.Levels.Add(SeriesManagementService.FromDescriptor(lvl, lvl.Value));
            }

            // Component-level overrides — display type, speech template, color.
            var line = price.Components.FirstOrDefault();
            if (line != null)
            {
                if (hints.DisplayType.HasValue)         line.DisplayType     = hints.DisplayType.Value;
                if (!string.IsNullOrEmpty(hints.SpeechTemplate)) line.SpeechTemplate = hints.SpeechTemplate!;
                if (!string.IsNullOrEmpty(hints.ColorHex))       line.ColorHex       = hints.ColorHex!;
            }

            // Propagate the mutations through the store so observers re-render and speech
            // picks up the new templates.
            _store.Dispatch(new UpdateSeriesAction(_store.State.ActiveSeries));
        }

        // NOTE on restore-path reconciliation:
        //   RestoreWorkspace rebuilds the saved series verbatim (after MigrateSeriesConfig
        //   rewrites legacy component names). It does NOT look up the provider's current
        //   data shape to strip incompatible core series — doing so would require making
        //   restore async, which cascades through LoadWorkspaceModal and the app startup
        //   path for little benefit. Instead, reconciliation happens lazily on the next
        //   LoadChartAsync call: InitializeDefaultSeries (above) is idempotent, shape-
        //   aware, and removes any stale core series in a single pass. Worst case the
        //   user sees a brief moment of stale Candles after loading a workspace until
        //   they click Load Chart — at which point the reconciler fixes it.
        //   If a future change adds an async restore path that CAN look up the provider,
        //   share the ResolveDesiredCoreStack helper to keep the two paths in sync.
        public void RestoreWorkspace(WorkspaceConfiguration config)
        {
            PineScript.Host.PineStopBatch.BeginRestore();
            _retiredSkipped.Clear();
            _trimNote = null;
            LastRestoreNotice = null;
            if (config == null) return;

            var allMeta = _indicatorService.GetAvailableIndicators();

            if (config.IsMultiTab)
            {
                RestoreMultiTabWorkspace(config, allMeta);
            }
            else
            {
                // Legacy single-tab format
                RestoreLegacySingleTab(config, allMeta);
            }

            RestoreActiveStrategies(config);

            LastRestoreNotice = WithTrimNote(Indicators.RetiredIndicators.ChartNotice(_retiredSkipped));
        }

        /// <summary>How many tabs a guest may still open, or null with no limit (everyone but a guest).</summary>
        private int? GuestTabsLeft() =>
            _visitor is { IsGuest: true }
                ? Math.Max(0, GuestTabLimit.MaxOwnTabs - GuestTabLimit.OwnTabCount(_store.State))
                : null;

        private string? WithTrimNote(string? notice) =>
            _trimNote == null ? notice : string.IsNullOrEmpty(notice) ? _trimNote : notice + " " + _trimNote;

        public void AppendWorkspace(WorkspaceConfiguration config)
        {
            PineScript.Host.PineStopBatch.BeginRestore();
            _retiredSkipped.Clear();
            _trimNote = null;
            LastRestoreNotice = null;
            if (config == null) return;

            var allMeta = _indicatorService.GetAvailableIndicators();
            var tabs = config.IsMultiTab
                ? config.Tabs
                : new List<TabConfiguration> { new()
                  {
                      Market = config.Market, Provider = config.Provider, Symbol = config.Symbol,
                      Timeframe = config.Timeframe, ViewportLength = config.ViewportLength,
                      Series = config.Series ?? new(), PaneHeightRatios = config.PaneHeightRatios ?? new(),
                  } };
            int activeIdx = config.IsMultiTab ? Math.Clamp(config.ActiveTabIndex, 0, tabs.Count - 1) : 0;

            // A lone tab with no chart on it is a fresh start, not something to keep.
            var st = _store.State;
            bool fillEmpty = st.TabCount == 1 && string.IsNullOrEmpty(st.Identity.Symbol);

            // A guest has room for two tabs in all; the first of these fills the empty one for free.
            if (GuestTabsLeft() is { } room)
            {
                int keep = Math.Min(tabs.Count, room + (fillEmpty ? 1 : 0));
                if (keep < tabs.Count)
                {
                    _trimNote = GuestTabLimit.TrimmedNote(keep, tabs.Count - keep);
                    tabs = tabs.Take(keep).ToList();
                }
                if (tabs.Count == 0) { LastRestoreNotice = _trimNote; return; }
                activeIdx = Math.Clamp(activeIdx, 0, tabs.Count - 1);
            }
            int first = fillEmpty ? st.ActiveTabIndex : st.TabCount;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (i == 0 && fillEmpty)
                {
                    foreach (var id in _store.State.ActiveSeries.Select(s => s.Id).ToList())
                        _store.Dispatch(new RemoveSeriesAction(id));
                }
                else
                {
                    // A new tab lands at the end (TabReducer.AddTab), so tab i is at first + i.
                    _store.Dispatch(new AddTabAction());
                }
                RestoreTabInto(tabs[i], allMeta);
            }

            if (_store.State.ActiveTabIndex != first + activeIdx)
                _store.Dispatch(new SwitchTabAction(first + activeIdx));
            SetPrimaryAndFocusFromRestore();

            AddActiveStrategies(config, replace: false);
            LastRestoreNotice = WithTrimNote(Indicators.RetiredIndicators.ChartNotice(_retiredSkipped));
        }

        public int ApplyIndicatorTemplate(IndicatorTemplate template, string name)
        {
            _retiredSkipped.Clear();
            LastRestoreNotice = null;
            if (template == null) return 0;

            var allMeta = _indicatorService.GetAvailableIndicators();
            string? focusedBefore = _store.State.FocusedSeriesId;

            // Rule one: what a template would SAVE is what applying REMOVES. Candles, price,
            // volume and heatmap belong to the data shape; drawings to this symbol's prices.
            var removed = _store.State.ActiveSeries
                .Where(s => !SeriesManagementService.IsCoreCode(s.Config.IndicatorCode) && !s.IsDrawing)
                .ToList();
            bool focusedRemoved = removed.Any(s => s.Id == focusedBefore);

            var ratiosBefore = _store.State.PaneHeightRatios != null
                ? _store.State.PaneHeightRatios.ToDictionary(kv => kv.Key, kv => kv.Value)
                : new Dictionary<string, float>();

            foreach (var series in removed)
                _store.Dispatch(new RemoveSeriesAction(series.Id));

            var added = new List<ChartSeries>();
            foreach (var saved in template.Series)
            {
                var config = saved.Clone();
                // Ids are per chart: applying the same template twice must not share them.
                config.Id = Guid.NewGuid().ToString();
                if (SkipRetired(config)) continue;
                MigrateSeriesConfig(config, allMeta);
                var meta = allMeta.FirstOrDefault(m =>
                    m.Code.Equals(config.IndicatorCode, StringComparison.OrdinalIgnoreCase));
                _seriesService.RestoreSeriesFromSaved(config, meta);
                var restored = _store.State.ActiveSeries.FirstOrDefault(s => s.Id == config.Id);
                if (restored != null) added.Add(restored);
            }

            RestorePaneHeightRatios(template.PaneHeightRatios);

            var ratiosAfter = _store.State.PaneHeightRatios != null
                ? _store.State.PaneHeightRatios.ToDictionary(kv => kv.Key, kv => kv.Value)
                : new Dictionary<string, float>();

            if (focusedRemoved)
                SetPrimaryAndFocusFromRestore();
            else if (focusedBefore != null
                     && _store.State.ActiveSeries.Any(s => s.Id == focusedBefore))
                _store.Dispatch(new SelectSeriesAction(focusedBefore));

            LastRestoreNotice = Indicators.RetiredIndicators.ChartNotice(_retiredSkipped);

            if (_undo != null && (removed.Count > 0 || added.Count > 0))
                _undo.Push(new Accessibility.SeriesReplaceUndo(
                    $"Apply indicator template {name}",
                    removed,
                    added,
                    ratiosBefore,
                    ratiosAfter,
                    restore: s => _store.Dispatch(new AddSeriesAction(s)),
                    remove: id => _store.Dispatch(new RemoveSeriesAction(id)),
                    setRatios: r => _store.Dispatch(new SetPaneHeightRatiosAction(r.ToImmutableDictionary()))));

            return added.Count;
        }

        public IReadOnlyList<string> ApplyLinkedForm(TabConfiguration form)
        {
            _retiredSkipped.Clear();
            var allMeta = _indicatorService.GetAvailableIndicators();
            var st = _store.State;

            // The toggles exactly as a restore puts them back (RestoreTabInto), each only if it differs.
            if (form.Renko != st.Renko || form.BrickBoxSize != st.BrickBoxSize)
                _store.Dispatch(new SetRenkoSettingsAction(form.Renko, form.BrickBoxSize));
            if (form.ChartStyle != _store.State.ChartStyle || form.IsHeikinAshi != _store.State.IsHeikinAshi)
                _store.Dispatch(new SetChartStyleAction(form.ChartStyle, form.IsHeikinAshi));
            if (form.ScaleMode != _store.State.ScaleMode || form.IsLogScale != _store.State.IsLogScale)
                _store.Dispatch(new SetPriceScaleAction(form.ScaleMode, form.IsLogScale));
            if (form.IsPriceInverted != _store.State.IsPriceInverted)
                _store.Dispatch(new SetPriceInvertedAction(form.IsPriceInverted));

            var incoming = new List<SeriesConfig>();
            foreach (var saved in form.Series ?? new())
            {
                var config = saved.Clone();
                if (SkipRetired(config)) continue;
                MigrateSeriesConfig(config, allMeta);
                incoming.Add(config);
            }

            // The new list in the sender's order. A series that is the same, field for field, is
            // kept as it is, values and all; one that changed is rebuilt under its own id, as a
            // restore would build it; one the sender no longer has is gone. One dispatch, so
            // nobody hears a half-applied chart, and no undo step: it was not this person's edit.
            var have = _store.State.ActiveSeries
                .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var next = new List<ChartSeries>();
            var fresh = new List<string>();
            foreach (var config in incoming)
            {
                have.TryGetValue(config.Id, out var old);
                if (old != null && Sharing.LinkedTabForm.SameSeries(WorkspaceLibraryService.CaptureConfig(old), config))
                {
                    next.Add(old);
                    continue;
                }

                var meta = allMeta.FirstOrDefault(m =>
                    m.Code.Equals(config.IndicatorCode, StringComparison.OrdinalIgnoreCase));
                var siblings = incoming
                    .Where(o => !ReferenceEquals(o, config) && o.Drawing is not { Type: not DrawingType.None }
                                && string.Equals(o.IndicatorCode, config.IndicatorCode, StringComparison.OrdinalIgnoreCase))
                    .Select(SeriesManagementService.ParameterSetOf)
                    .ToList();
                var series = _seriesService.Materialize(config, meta, siblings);

                // The chart's own series hold no values of their own to work out again; a changed
                // colour keeps the bars it is drawing.
                if (old != null && SeriesManagementService.IsCoreCode(config.IndicatorCode))
                    series = new ChartSeries(series.Config, old.Data) { IsProfile = series.IsProfile, Drawing = series.Drawing };
                else
                    fresh.Add(series.Id);
                next.Add(series);
            }
            _store.Dispatch(new UpdateSeriesAction(next.ToImmutableList()));

            var ratios = form.PaneHeightRatios ?? new();
            var current = _store.State.PaneHeightRatios;
            if (ratios.Count > 0)
                RestorePaneHeightRatios(ratios);
            else if (current is { Count: > 0 })
                _store.Dispatch(new SetPaneHeightRatiosAction(ImmutableDictionary<string, float>.Empty));

            var focused = _store.State.FocusedSeriesId;
            if (focused == null || !_store.State.ActiveSeries.Any(x => x.Id == focused))
                SetPrimaryAndFocusFromRestore();

            LastRestoreNotice = Indicators.RetiredIndicators.ChartNotice(_retiredSkipped);
            return fresh;
        }

        /// <summary>
        /// Whether a saved series names an indicator that was removed from the app. Such a series
        /// is NOT restored: with no provider behind it, the unknown-code fallback would rebuild it
        /// verbatim as a series that never computes — a line on the series list that draws
        /// nothing and says nothing. It is skipped and named in <see cref="LastRestoreNotice"/>.
        /// </summary>
        private bool SkipRetired(SeriesConfig seriesConfig)
        {
            if (!Indicators.RetiredIndicators.IsRetired(seriesConfig.IndicatorCode)) return false;
            _retiredSkipped.Add(seriesConfig.IndicatorCode);
            return true;
        }

        /// <summary>
        /// Re-activates the strategies that were live when the workspace was saved.
        /// REPLACE semantics: loading a workspace means "give me that state back",
        /// so currently-active strategies are removed first. Each saved record is
        /// looked up in the library (a deleted spec is skipped with a log — the
        /// workspace must still load) and re-bound to its SAVED symbol, not the
        /// currently-focused chart. Roslyn-script specs need async compilation and
        /// are handled by StrategyAutoLoader's IsAutoActivate path instead.
        /// </summary>
        private void RestoreActiveStrategies(WorkspaceConfiguration config) => AddActiveStrategies(config, replace: true);

        /// <param name="replace">True for a load that replaces the workspace: the running
        /// strategies are removed first. False for "Open as new tabs": they keep running, and a
        /// saved one already running on the same chart (same spec, same chart) is skipped.</param>
        private void AddActiveStrategies(WorkspaceConfiguration config, bool replace)
        {
            if (_strategyEngine == null || _strategyFactory == null || _strategyLibrary == null) return;
            if (config.ActiveStrategies == null) return;

            if (replace)
                foreach (var existing in _strategyEngine.ActiveStrategies.ToList())
                    _strategyEngine.RemoveStrategy(existing.InstanceId);

            foreach (var saved in config.ActiveStrategies)
            {
                try
                {
                    var spec = _strategyLibrary.All.FirstOrDefault(s => s.Id == saved.SpecId);
                    if (spec == null || !string.IsNullOrWhiteSpace(spec.RoslynSource)) continue;

                    var strategy = _strategyFactory.Create(spec);
                    var mode = Enum.TryParse<Sdk.Strategies.StrategyExecutionMode>(saved.ExecutionMode, out var m)
                        ? m : spec.ExecutionMode;
                    Sdk.Models.ChartIdentity? chart =
                        string.IsNullOrEmpty(saved.ChartProvider) || string.IsNullOrEmpty(saved.ChartSymbol)
                            ? null
                            : new Sdk.Models.ChartIdentity(saved.ChartMarket ?? "", saved.ChartProvider,
                                                           saved.ChartSymbol, saved.ChartTimeframe ?? "");
                    if (!replace && _strategyEngine.ActiveStrategies.Any(a => a.SpecId == spec.Id
                            && (a.Chart is ChartIdentity running && chart is ChartIdentity wanted
                                    ? Strategies.StrategyBinding.SameChart(running, wanted)
                                    : a.Chart == null && chart == null
                                      && string.Equals(a.Symbol, saved.Symbol, StringComparison.OrdinalIgnoreCase))))
                        continue;
                    string id = _strategyEngine.AddStrategy(strategy, new Dictionary<string, object>(),
                        mode, specId: spec.Id, bindSymbol: saved.Symbol, bindChart: chart);
                    if (saved.IsPaused) _strategyEngine.PauseStrategy(id, true);
                }
                catch (Exception)
                {
                    // A bad spec must never block workspace load; the rest restore.
                }
            }
        }

        private void RestoreMultiTabWorkspace(WorkspaceConfiguration config, List<IndicatorMetadata> allMeta)
        {
            // Restore the first tab's series into the active workspace state.
            // Additional tabs are added via AddTabAction + SwitchTabAction.
            if (config.Tabs.Count == 0) return;

            // A guest's first two tabs only (the tab already in the store takes the first).
            var tabs = config.Tabs;
            if (GuestTabsLeft() is { } room && tabs.Count > 1 + room)
            {
                _trimNote = GuestTabLimit.TrimmedNote(1 + room, tabs.Count - 1 - room);
                tabs = tabs.Take(1 + room).ToList();
            }

            // Tabs are restored IN CONFIG ORDER, so store index N holds config tab N.
            //
            // This used to restore the SAVED ACTIVE tab into the store's existing slot
            // (store 0) and then append the others in config order at store 1..n, before
            // dispatching SwitchTabAction with the CONFIG index. With config.Tabs = [A, B, C]
            // and ActiveTabIndex = 1: B landed at store 0, A at store 1, C at store 2, and the
            // switch activated store 1 — which is A. The user resumed on the wrong chart with
            // the tab bar in the wrong order, every single time they saved while any tab but
            // the first was focused.
            //
            // Restoring in config order makes the two index spaces the same one, so the
            // SwitchTabAction below means what it says.
            int activeIdx = Math.Clamp(config.ActiveTabIndex, 0, tabs.Count - 1);

            // Config tab 0 goes into the slot the store already has.
            RestoreTabInto(tabs[0], allMeta);

            // The rest each open a new tab, which snapshots the current one and creates a
            // blank active — so they land at store 1, 2, ... in config order.
            for (int i = 1; i < tabs.Count; i++)
            {
                _store.Dispatch(new AddTabAction());
                RestoreTabInto(tabs[i], allMeta);
            }

            // Switch back to the originally active tab. Store index == config index now.
            if (tabs.Count > 1)
            {
                _store.Dispatch(new SwitchTabAction(activeIdx));
            }

            // Set the primary series and focus based on what actually got restored.
            // Workspaces saved before Phase 4 may not contain a Candles series (single-
            // value analytics tabs), so we can't assume Candles exists — fall back to
            // Price, then to whatever the first active series is.
            SetPrimaryAndFocusFromRestore();
        }

        /// <summary>One saved tab into the tab in front: chart, toggles, series, panes, zoom.</summary>
        private void RestoreTabInto(TabConfiguration tab, List<IndicatorMetadata> allMeta)
        {
            if (!string.IsNullOrEmpty(tab.Symbol))
            {
                _store.Dispatch(new SetIdentityAction(new ChartIdentity
                {
                    // Heal a Market field that grew ("Crypto|Crypto|Crypto|Spot") before the
                    // producer loop in MarketOrchestrator was closed on 2026-09-11. The fix
                    // stops new growth; it cannot shrink a file already on disk, and the
                    // grown value orphans every cache and background-monitor key that includes
                    // it. Normalising on restore means the first open repairs the session.
                    Market = MarketKey.Normalize(tab.Market),
                    Provider = tab.Provider,
                    Symbol = tab.Symbol,
                    Timeframe = tab.Timeframe
                }));
            }

            // Restore display toggles. The chart type is the pair the user chose — Candles,
            // Heikin Ashi, Line, Area, Renko, range bars or line break — so it goes back in one
            // action; a file saved before ChartStyle existed reads as Candles, which is what it was
            // showing. The built types' per-tab settings ride beside it, before the style so the
            // first build uses them.
            if (tab.Renko != _store.State.Renko || tab.BrickBoxSize != _store.State.BrickBoxSize)
                _store.Dispatch(new SetRenkoSettingsAction(tab.Renko, tab.BrickBoxSize));
            if (tab.ChartStyle != _store.State.ChartStyle || tab.IsHeikinAshi != _store.State.IsHeikinAshi)
                _store.Dispatch(new SetChartStyleAction(tab.ChartStyle, tab.IsHeikinAshi));
            // Scale mode and the log flag are one choice, restored in one action. A file saved
            // before ScaleMode existed reads as Regular — the axis it was showing — and the
            // reducer refuses the impossible pair (Percent plus log).
            if (tab.ScaleMode != _store.State.ScaleMode || tab.IsLogScale != _store.State.IsLogScale)
                _store.Dispatch(new SetPriceScaleAction(tab.ScaleMode, tab.IsLogScale));
            // Upside down or upright; a file saved before the field existed reads upright.
            if (tab.IsPriceInverted != _store.State.IsPriceInverted)
                _store.Dispatch(new SetPriceInvertedAction(tab.IsPriceInverted));

            // Restore series
            RestoreSeriesFromTab(tab, allMeta);

            // Restore pane height ratios
            RestorePaneHeightRatios(tab.PaneHeightRatios);

            // Restore this tab's saved zoom width before its snapshot is taken
            // (before data loads — see RestoreViewportLength).
            RestoreViewportLength(tab.ViewportLength);

            // How much history the tab opens with, and that it keeps the zoom above:
            // read by DataManager when this tab's data first loads.
            if (!string.IsNullOrEmpty(tab.Symbol))
                _store.Dispatch(new SetRestoredLoadAction(new RestoredTabLoad(_store.State.Identity, HistoryFromForTab(tab))));

            // A shared tab comes back still shared: the link belongs to the tab. Only one tab
            // carries a share, so a second copy (opening the same workspace as new tabs) does
            // not. Whether the share is still live, and still this person's, is checked once the
            // tabs are restored (ILinkedChartsPanel.TabsRestored).
            if (Sharing.SharedChartAddress.IsId(tab.SharedChartId) && !CarriesShare(_store.State, tab.SharedChartId!))
                _store.Dispatch(new SetTabLinkAction(new TabLink(TabLinkRole.SharedOwner, tab.SharedChartId!, "")));
        }

        private static bool CarriesShare(WorkspaceState state, string key) =>
            state.ActiveTabLink?.Key == key || (state.TabSnapshots?.Any(t => t.Link?.Key == key) ?? false);

        /// <summary>
        /// How far back a restored tab's history should reach: the first bar it had when saved,
        /// or the oldest anchor of any drawing on it, whichever is earlier. A drawing anchored
        /// before the loaded history is otherwise drawn from the first loaded bar with the
        /// wrong slope (DrawingCalculatorHelper snaps an early anchor to bar 0). Null when the
        /// tab saved no depth and has no drawings: it opens with the usual 200 bars.
        /// Retired indicators are skipped, as the restore skips them.
        /// </summary>
        public static DateTime? HistoryFromForTab(TabConfiguration tab)
        {
            DateTime? earliest = tab.EarliestBarDate;
            foreach (var s in tab.Series ?? new())
            {
                if (s.Drawing is not { Type: not DrawingType.None } d) continue;
                if (Indicators.RetiredIndicators.IsRetired(s.IndicatorCode)) continue;
                for (int slot = 1; slot <= DrawingData.MaxAnchors; slot++)
                    if (d.GetAnchorDate(slot) is { } date && (earliest is null || date < earliest)) earliest = date;
            }
            return earliest;
        }

        private void RestoreLegacySingleTab(WorkspaceConfiguration config, List<IndicatorMetadata> allMeta)
        {
            if (config.Series?.Count > 0)
            {
                foreach (var seriesConfig in config.Series)
                {
                    if (SkipRetired(seriesConfig)) continue;
                    MigrateSeriesConfig(seriesConfig, allMeta);
                    var meta = allMeta.FirstOrDefault(m =>
                        m.Code.Equals(seriesConfig.IndicatorCode, StringComparison.OrdinalIgnoreCase));
                    _seriesService.RestoreSeriesFromSaved(seriesConfig, meta);
                }

                RestorePaneHeightRatios(config.PaneHeightRatios);
                RestoreViewportLength(config.ViewportLength);
            }

            SetPrimaryAndFocusFromRestore();
        }

        /// <summary>
        /// Chooses the primary series id for a newly-restored workspace and sets focus on it.
        /// Preference order: CANDLES (OHLCV workspaces) → PRICE (single-value analytics) →
        /// the first active series as a last resort. This replaces the old assumption that
        /// CANDLES always exists and is always the focus target.
        /// </summary>
        private void SetPrimaryAndFocusFromRestore()
        {
            var active = _store.State.ActiveSeries;
            string? primaryId = null;
            if      (active.Any(s => s.Id == CoreSeriesIds.Candles)) primaryId = CoreSeriesIds.Candles;
            else if (active.Any(s => s.Id == CoreSeriesIds.Price))   primaryId = CoreSeriesIds.Price;
            else if (active.Count > 0)                                primaryId = active[0].Id;

            if (primaryId == null) return;

            _store.Dispatch(new SetPrimarySeriesIdAction(primaryId));
            _store.Dispatch(new SelectSeriesAction(primaryId));
            _store.Dispatch(new SetInteractionContextAction(InteractionContext.Series));
        }

        private void RestoreSeriesFromTab(TabConfiguration tab, List<IndicatorMetadata> allMeta)
        {
            if (tab.Series?.Count > 0)
            {
                foreach (var seriesConfig in tab.Series)
                {
                    if (SkipRetired(seriesConfig)) continue;
                    MigrateSeriesConfig(seriesConfig, allMeta);
                    var meta = allMeta.FirstOrDefault(m =>
                        m.Code.Equals(seriesConfig.IndicatorCode, StringComparison.OrdinalIgnoreCase));
                    _seriesService.RestoreSeriesFromSaved(seriesConfig, meta);
                }
            }
        }

        private void RestorePaneHeightRatios(Dictionary<string, float>? savedRatios)
        {
            if (savedRatios == null || savedRatios.Count == 0) return;

            var ratios = new Dictionary<string, float>(savedRatios);

            // Clamp any saved ratio below a minimum viable height.
            const float MinRatioFloor = 0.15f;
            foreach (var key in ratios.Keys.ToList())
                ratios[key] = Math.Max(ratios[key], MinRatioFloor);

            _store.Dispatch(new SetPaneHeightRatiosAction(ratios.ToImmutableDictionary()));
        }

        /// <summary>
        /// Restores a tab's saved ZOOM WIDTH (viewport bar count). Dispatched while the tab's
        /// data is still empty, so the subsequent initial load computes its live-edge window
        /// from this length instead of the default — previously the saved viewport was written
        /// to disk but never re-applied, so every load/resume snapped to the default zoom.
        ///
        /// The saved absolute scroll INDEX is deliberately not restored: after a reload the
        /// history depth and live edge differ, so a stored index would point at the wrong bar.
        /// Opening at the live edge with the user's zoom width is the correct, stable behavior.
        /// </summary>
        private void RestoreViewportLength(int savedLength)
        {
            if (savedLength > 0)
                _store.Dispatch(new ZoomAction(savedLength)); // reducer clamps to a valid range
        }

        /// <summary>
        /// Migrates a saved <see cref="SeriesConfig"/> to the current metadata:
        /// <list type="bullet">
        ///   <item>Removes any Cloud-type components (now rendered via CloudFills).</item>
        ///   <item>Adds any CloudFill definitions that are in the current metadata but missing from the saved config.</item>
        ///   <item>Moves the series onto the pane the current metadata assigns it — in particular
        ///   off the retired shared "Oscillator" pane and onto a pane of its own.</item>
        /// </list>
        /// </summary>
        /// <remarks>Public because the background monitor restores a saved tab's series with the
        /// browser closed (<c>HeadlessChart</c>) and must migrate the same way this
        /// restore does — a saved "Candle Body" is "body" in both places or in neither.</remarks>
        public static void MigrateSeriesConfig(SeriesConfig config, List<IndicatorMetadata> allMeta)
        {
            // ── Heal a price pane poisoned by a zero level ──────────────────────────────
            //
            // The 0 key used to add a level at LITERAL ZERO whatever series held focus, because
            // it was written for oscillators. Pressing it on the price series left
            // {"Name":"Zero","Value":0.0} on CANDLES, and levels persist — so the chart came back
            // with its y-axis running from the origin at every launch, price action crushed into
            // the top sliver of the pane, and the price line's pitch swing crushed with it.
            //
            // The KEY was fixed on 2026-09-06 (see ReferenceLevelPlacement: on a price pane the
            // level goes at the cursor price, because a price pane has no meaningful constant).
            // What was never done is clearing the ones ALREADY SAVED. Cody's workspace still
            // carried one on 2026-09-22, three weeks later, and it cost two wrong diagnoses
            // before anyone thought to read the file: a fix to the writer does nothing for the
            // data the old writer produced, and nobody re-derives a level by hand.
            //
            // Only levels that cannot be prices go. A support line at 52,000 on a 60,000 chart is
            // exactly what this feature is for and stays; the test is the one the axis itself
            // uses, so the two cannot drift apart.
            if (Input.ReferenceLevelPlacement.IsPricePane(config.Pane) && config.Levels.Count > 0)
            {
                var doomed = config.Levels
                    .Where(l => l.Value == 0.0 || double.IsNaN(l.Value))
                    .ToList();
                foreach (var l in doomed) config.Levels.Remove(l);
            }

            // Phase 5 (2026-04-09): rename legacy Candles/Price component names to the
            // new snake_case machine names introduced in Phase 2. Old workspaces saved
            // "Candle Body" / "Upper Wick" / "Lower Wick" / "Close" as component Names;
            // new metadata uses body / upper_wick / lower_wick / line. Rewriting here
            // keeps the saved state compatible without a schema version bump. DataMapping
            // is regenerated by the factory on restore so we only need to touch Name.
            string codeUp = config.IndicatorCode?.ToUpperInvariant() ?? "";
            if (codeUp == "CANDLES" || codeUp == "PRICE")
            {
                foreach (var comp in config.Components)
                {
                    comp.Name = comp.Name switch
                    {
                        "Candle Body" => "body",
                        "Upper Wick"  => "upper_wick",
                        "Lower Wick"  => "lower_wick",
                        "Close"       => "line",
                        _             => comp.Name
                    };
                }
            }

            // Remove stale Cloud-type components (they are now handled by CloudFills).
            var cloudComps = config.Components
                .Where(c => c.DisplayType == ComponentDisplayType.Cloud)
                .ToList();
            foreach (var c in cloudComps) config.Components.Remove(c);

            // Merge missing cloud fills from current metadata defaults.
            var meta = allMeta.FirstOrDefault(m =>
                m.Code.Equals(config.IndicatorCode, StringComparison.OrdinalIgnoreCase));
            if (meta == null) return;

            if (codeUp == "CIPHER_B") MigrateCipherBSettings(config, meta);

            // THE PANE IS DERIVED, NOT RESTORED — the same rule as the name (see MaterializeSaved).
            //
            // Until 2026-09-11 thirty indicators declared one shared "Oscillator" pane, so every
            // workspace saved before then carries RSI and MACD on one pane with one range, and
            // the RSI in it is pitch-flat. Nothing a user can do writes a series' pane — no dialog
            // offers the choice, the only writer is the model factory copying the metadata's
            // answer — so the saved string is the metadata's answer AS IT STOOD WHEN THE FILE WAS
            // WRITTEN, and re-deriving it here is how a saved workspace heals without being
            // re-built by hand. A drawing or core series never reaches this line (meta is null).
            string savedPane = config.Pane;
            config.Pane = config.PanePinned && !string.IsNullOrWhiteSpace(savedPane)
                ? savedPane
                : PaneAssignmentService.PaneFor(meta);

            // A series that moves OFF an oscillator pane ONTO the price pane leaves its levels
            // behind. They were constants on the oscillator's own scale — the old Cipher C's
            // ±75 and ±90 (rebuilt on 2026-10-21 as a cycle-low overlay on the candles) — and
            // on a price pane a level at 90 is a price of 90: it pins the y-axis near zero and
            // crushes the candles, the zero-level case above in another form. A level the user
            // placed by hand was on that same oscillator scale, so it goes too.
            if (config.Levels.Count > 0 && !Input.ReferenceLevelPlacement.IsPricePane(savedPane)
                && Input.ReferenceLevelPlacement.IsPricePane(config.Pane))
                config.Levels.Clear();

            // THE DIRECTIONAL PITCH PAIR IS DERIVED, NOT RESTORED — the same rule as the pane, for
            // the same reason: no dialog writes BullishFrequency/BearishFrequency, so the saved
            // numbers are the factory's answer as it stood when the file was written. Core series
            // (Candles/Volume/Price) are restored as-is by RestoreSeriesFromSaved, so without this
            // line a resumed session kept Volume on the body's 440/220 — the collision fixed on
            // 2026-09-19 — for exactly the user who had been listening to it longest.
            foreach (var compMeta in meta.Components)
            {
                if (!compMeta.DefaultBullishFrequency.HasValue && !compMeta.DefaultBearishFrequency.HasValue) continue;
                foreach (var comp in config.Components)
                {
                    if (!comp.Name.Equals(compMeta.Name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (compMeta.DefaultBullishFrequency.HasValue) comp.BullishFrequency = compMeta.DefaultBullishFrequency.Value;
                    if (compMeta.DefaultBearishFrequency.HasValue) comp.BearishFrequency = compMeta.DefaultBearishFrequency.Value;
                }
            }

            // A cloud fill is never authored by the user either — only a provider declares one, and the
            // user can only show or hide it — so a saved fill the indicator no longer declares is a
            // stale default, and it goes (as the fixed zone bands below). Cipher B's Anchor Fill and
            // WT Fill were removed on 2026-10-31: Market Cipher B draws neither, and a save that had
            // WT Fill shown would otherwise keep shading between the two waves.
            config.CloudFills.RemoveAll(f => !meta.DefaultCloudFills.Any(d =>
                f.UpperComponentName.Equals(d.UpperComponentName, StringComparison.OrdinalIgnoreCase) &&
                f.LowerComponentName.Equals(d.LowerComponentName, StringComparison.OrdinalIgnoreCase)));

            foreach (var fill in meta.DefaultCloudFills)
            {
                var saved = config.CloudFills.FirstOrDefault(f =>
                    f.UpperComponentName.Equals(fill.UpperComponentName, StringComparison.OrdinalIgnoreCase) &&
                    f.LowerComponentName.Equals(fill.LowerComponentName, StringComparison.OrdinalIgnoreCase));
                if (saved == null)
                {
                    var copy = fill.Clone();
                    copy.ProviderIsVisible = fill.IsVisible;
                    config.CloudFills.Add(copy);
                    continue;
                }

                // Saved fills are restored wholesale (MaterializeSaved), so this is where a changed
                // DEFAULT visibility reaches them: shown or hidden as the indicator now declares,
                // unless the user had changed it (ProviderDefaultVisibility). Cipher B's Anchor
                // Fill, hidden by default on 2026-10-17, was the case that needed it (removed
                // 2026-10-31).
                saved.IsVisible = ProviderDefaultVisibility.Resolve(
                    saved.IsVisible, saved.ProviderIsVisible, fill.IsVisible,
                    ProviderDefaultVisibility.RetiredCloudFillDefault(config.IndicatorCode ?? "", fill.DisplayName));
                saved.ProviderIsVisible = fill.IsVisible;
            }

            // A FIXED zone band (one with a top and a bottom) is never authored by the user — only
            // a provider declares one, and the user can only hide it. So a saved fixed band the
            // provider no longer declares is a stale default, and it goes: Cipher B's coloured
            // "OB Zone" / "OS Zone" were retired on 2026-10-17 (Market Cipher B draws plain level
            // lines), and without this every saved chart kept painting them.
            config.ZoneBands.RemoveAll(b => b.IsFixedMode && !meta.DefaultZoneBands.Any(d =>
                d.IsFixedMode && d.DisplayName.Equals(b.DisplayName, StringComparison.OrdinalIgnoreCase)));

            // And for the same reason a saved fixed band the provider still declares takes the
            // declaration's look and place; only whether it is shown is the user's. Cipher B's
            // Money Flow Bar moved from 30% at −92…−100 to Market Cipher B 2.4.0's 40% at
            // −93…−103 on 2026-10-31, and placed by Trigger 2 (ParameterBinding moves it there).
            foreach (var saved in config.ZoneBands.Where(b => b.IsFixedMode))
            {
                var d = meta.DefaultZoneBands.FirstOrDefault(x => x.IsFixedMode
                    && x.DisplayName.Equals(saved.DisplayName, StringComparison.OrdinalIgnoreCase));
                if (d == null) continue;
                saved.ColorHex = d.ColorHex;
                saved.NegativeColorHex = d.NegativeColorHex;
                saved.SignComponentName = d.SignComponentName;
                saved.FixedTop = d.FixedTop;
                saved.FixedBottom = d.FixedBottom;
                saved.AnchorParameter = d.AnchorParameter;
                saved.AnchorValue = d.AnchorValue;
            }

            // Merge missing zone bands from current metadata defaults. Matched on the component
            // AND the name: every fixed band has an empty ComponentName, so matching on that alone
            // let the first saved fixed band stand in for every new one.
            foreach (var band in meta.DefaultZoneBands)
            {
                bool exists = config.ZoneBands.Any(b =>
                    b.ComponentName.Equals(band.ComponentName, StringComparison.OrdinalIgnoreCase) &&
                    b.DisplayName.Equals(band.DisplayName, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                    config.ZoneBands.Add(band.Clone());
            }
        }

        /// <summary>
        /// A saved Cipher B's settings brought to Market Cipher B 2.4.0's (2026-10-31, Cody: "all
        /// options found in the trading view version also in our version, true to spec").
        ///
        /// <para>Only what the indicator declares survives: the settings that went on 2026-10-31
        /// (Money Flow Formula, Buy Dot Rule, Threshold Mode and the numbers only they read, then
        /// the four wave and money-flow periods MCB does not offer) would otherwise be listed in
        /// Properties under their raw keys, doing nothing. A declared setting the save lacks is
        /// added at its default, or Properties would not show it. The old Buy Dot Level (60, how
        /// deep below zero) becomes Over Sold Level 1 (−60), the same threshold, when it was moved
        /// from 60.</para>
        ///
        /// <para>The four lines are their settings now (LevelDescriptor.ValueParameter), so a line
        /// the user moved before that gives its setting its value: otherwise the setting's default
        /// would move it back on load.</para>
        /// </summary>
        internal static void MigrateCipherBSettings(SeriesConfig config, IndicatorMetadata meta)
        {
            if (!config.Parameters.ContainsKey(CipherBProvider.ParamOSLevel1)
                && config.Parameters.TryGetValue("BuyDotLevel", out double buyDot) && !double.IsNaN(buyDot)
                && Math.Abs(Math.Abs(buyDot) - 60) > 1e-9)
                config.Parameters[CipherBProvider.ParamOSLevel1] = -Math.Abs(buyDot);
            foreach (var bound in new CipherBProvider().GetDefaultLevels("CIPHER_B").Where(d => d.ValueParameter != null))
            {
                if (config.Parameters.ContainsKey(bound.ValueParameter!)) continue;
                var saved = config.Levels.FirstOrDefault(l => !l.IsUserDefined && l.Name == bound.Name);
                if (saved != null && !double.IsNaN(saved.Value)) config.Parameters[bound.ValueParameter!] = saved.Value;
            }

            var declared = new HashSet<string>(meta.Parameters.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var key in config.Parameters.Keys.Where(k => !declared.Contains(k)).ToList())
                config.Parameters.Remove(key);
            foreach (var key in config.StringParameters.Keys.Where(k => !declared.Contains(k)).ToList())
                config.StringParameters.Remove(key);

            foreach (var p in meta.Parameters)
            {
                if (config.Parameters.ContainsKey(p.Name) || config.StringParameters.ContainsKey(p.Name)) continue;
                if (p.DataType == typeof(string)) config.StringParameters[p.Name] = Convert.ToString(p.DefaultValue, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                else if (p.DataType == typeof(bool)) config.Parameters[p.Name] = p.DefaultValue is true ? 1 : 0;
                else config.Parameters[p.Name] = Convert.ToDouble(p.DefaultValue ?? 0.0, System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}
