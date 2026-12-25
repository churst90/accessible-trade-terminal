using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Services.Strategies
{
    /// <summary>
    /// Constructs a runnable <c>ConfigurableStrategy</c> from a serialized <see cref="StrategySpec"/>.
    /// Exists so the strategy modal (Session D) and any persistence-load path can create
    /// instances without manually wiring evaluator / resolver / catalog / event bus dependencies.
    /// </summary>
    public interface IConfigurableStrategyFactory
    {
        /// <summary>
        /// Creates a configured strategy ready to be passed to <c>IStrategyEngine.AddStrategy</c>.
        /// </summary>
        /// <param name="spec">The serialized strategy specification.</param>
        /// <param name="instanceId">Optional caller-supplied instance id; a GUID is generated if null.</param>
        AccessibleTrader.Sdk.Strategies.ITradingStrategy Create(StrategySpec spec, string? instanceId = null);

        /// <summary>
        /// Creates the strategy for an outline the outline library holds, or null when the factory
        /// cannot (a not-migrated outline, or a factory with no outline support).
        /// </summary>
        AccessibleTrader.Sdk.Strategies.ITradingStrategy? CreateFromOutline(
            AccessibleTrader.Core.Strategies.Outline.StrategyOutline outline, string? instanceId = null) => null;
    }

    /// <inheritdoc />
    public class ConfigurableStrategyFactory : IConfigurableStrategyFactory
    {
        private readonly IConditionEvaluator _evaluator;
        private readonly IRiskPlanResolver _resolver;
        private readonly ISignalCatalog _catalog;
        private readonly AccessibleTrader.Core.Services.IEventBus _eventBus;
        private readonly IMultiTimeframeDataService? _mtf;
        private readonly IBacktestWarmupAnalyzer? _warmupAnalyzer;

        /// <summary>
        /// The account's live cash, already maintained for the quick-trade sizing path.
        ///
        /// <para>Optional: absent, every strategy sizes against its plan's static
        /// <c>NotionalEquity</c>, which is the pre-2026-08-27 behaviour and the only honest
        /// answer for a host with no account attached. Present, a strategy on a $500 account
        /// stops being sized against a 10000 someone left in the risk editor.</para>
        /// </summary>
        private readonly AccessibleTrader.Core.Services.Trading.QuickTradeEquity? _equity;
        private readonly IOutlineLibrary? _outlines;
        private static readonly AccessibleTrader.Core.Strategies.Outline.OutlineMigrator _migrator = new();

        public ConfigurableStrategyFactory(
            IConditionEvaluator evaluator,
            IRiskPlanResolver resolver,
            ISignalCatalog catalog,
            AccessibleTrader.Core.Services.IEventBus eventBus,
            IMultiTimeframeDataService? mtf = null,
            IBacktestWarmupAnalyzer? warmupAnalyzer = null,
            AccessibleTrader.Core.Services.Trading.QuickTradeEquity? equity = null,
            IOutlineLibrary? outlines = null)
        {
            _outlines  = outlines;
            _evaluator = evaluator;
            _resolver  = resolver;
            _catalog   = catalog;
            _eventBus  = eventBus;
            _mtf       = mtf;
            _warmupAnalyzer = warmupAnalyzer;
            _equity    = equity;
        }

        public AccessibleTrader.Sdk.Strategies.ITradingStrategy Create(StrategySpec spec, string? instanceId = null)
        {
            // Factory-created live strategies wait for at least the default backtest warmup,
            // and longer when the analyzer says their indicators need more history. Without
            // an analyzer its recommendation is zero, so the default floor still applies. A
            // custom BacktestConfig warmup is per-run and is not stored with the spec. As in a
            // backtest, the warmup bars are fed-only: the strategy first evaluates once history
            // holds warmup + 1 bars (201 by default).
            int analyzerWarmup = _warmupAnalyzer?.RecommendedWarmup(spec) ?? 0;
            int warmup = Math.Max(analyzerWarmup, BacktestConfig.DefaultWarmupBars);

            // A migrated strategy runs as its outline (STRATEGY_DESIGN 14.10 item 17). The outline is
            // used only while it still IS this spec: a spec edited in memory and not saved, a Strategy
            // Lab variant with the same id, a script, and a not-migrated outline all run as the spec.
            if (OutlineFor(spec) is { } outline)
                return BuildOutlineStrategy(outline, instanceId, warmup);

            return new AccessibleTrader.Core.Strategies.ConfigurableStrategy(
                spec,
                _evaluator,
                _resolver,
                _catalog,
                _eventBus,
                instanceId ?? System.Guid.NewGuid().ToString("N"),
                _mtf,
                warmup,
                // Returns NULL until a balance has actually been reported: QuickTradeEquity
                // .Latest is 0 before then, and 0 would read as "an account with nothing in
                // it" rather than "we do not know yet". Sizing must fall back to the plan's
                // notional in that window, not refuse — a strategy that silently never fires
                // is indistinguishable from a market with no signals.
                EquityOrNull());
        }

        private Func<double?>? EquityOrNull() =>
            _equity == null ? null : () => _equity.Latest > 0 ? _equity.Latest : (double?)null;

        public AccessibleTrader.Sdk.Strategies.ITradingStrategy? CreateFromOutline(
            AccessibleTrader.Core.Strategies.Outline.StrategyOutline outline, string? instanceId = null)
        {
            if (!CanBuildFromOutline(outline)) return null;
            int warmup = BacktestConfig.DefaultWarmupBars;
            try
            {
                if (_warmupAnalyzer != null)
                    warmup = Math.Max(warmup, _warmupAnalyzer.RecommendedWarmup(_migrator.ToSpec(outline)));
            }
            catch (Exception) { /* an outline the old spec cannot hold: the default floor */ }
            return BuildOutlineStrategy(outline, instanceId, warmup);
        }

        /// <summary>False for an outline <see cref="CreateFromOutline"/> refuses: not migrated, no entries, or a script.</summary>
        public static bool CanBuildFromOutline(AccessibleTrader.Core.Strategies.Outline.StrategyOutline outline) =>
            outline.PreOutlineSpec == null && outline.Entries.Count > 0 && string.IsNullOrWhiteSpace(outline.RoslynSource);

        private AccessibleTrader.Sdk.Strategies.ITradingStrategy BuildOutlineStrategy(
            AccessibleTrader.Core.Strategies.Outline.StrategyOutline outline, string? instanceId, int warmup) =>
            new AccessibleTrader.Core.Strategies.Outline.OutlineStrategy(
                outline,
                new AccessibleTrader.Core.Strategies.Outline.OutlineConditionEvaluator(_evaluator),
                _resolver,
                _eventBus,
                instanceId ?? System.Guid.NewGuid().ToString("N"),
                _mtf,
                _catalog,
                warmup,
                EquityOrNull());

        /// <summary>The library's outline for this spec, when the spec is that outline's own spec view; otherwise null.</summary>
        private AccessibleTrader.Core.Strategies.Outline.StrategyOutline? OutlineFor(StrategySpec spec)
        {
            if (_outlines == null || !string.IsNullOrWhiteSpace(spec.RoslynSource)) return null;
            var outline = _outlines.GetOutlineById(spec.Id);
            if (outline == null || outline.PreOutlineSpec != null || outline.Entries.Count == 0
                || !string.IsNullOrWhiteSpace(outline.RoslynSource)) return null;
            try
            {
                string mine = System.Text.Json.JsonSerializer.Serialize(spec, JsonStrategyLibrary._options);
                string theirs = System.Text.Json.JsonSerializer.Serialize(_migrator.ToSpec(outline), JsonStrategyLibrary._options);
                return mine == theirs ? outline : null;
            }
            catch (Exception) { return null; }
        }
    }
}
