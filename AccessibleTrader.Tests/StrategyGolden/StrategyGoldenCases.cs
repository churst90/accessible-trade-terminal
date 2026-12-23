using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.StrategyGolden;

internal sealed record GoldenCoverage(
    IReadOnlySet<StopSourceKind> Stops,
    IReadOnlySet<TargetSourceKind> Targets,
    IReadOnlySet<SizingMode> Sizings,
    IReadOnlySet<StopAdjustOnTp1> Adjusts,
    IReadOnlySet<LeafOperator> Leaves)
{
    public static readonly GoldenCoverage Empty = new(
        new HashSet<StopSourceKind>(), new HashSet<TargetSourceKind>(),
        new HashSet<SizingMode>(), new HashSet<StopAdjustOnTp1>(), new HashSet<LeafOperator>());

    public static GoldenCoverage From(RiskPlan plan, ConditionNode condition)
    {
        var stops = new HashSet<StopSourceKind> { plan.Stop.Kind };
        var targets = new HashSet<TargetSourceKind>(plan.TpLadder.Select(r => r.Kind));
        var sizings = new HashSet<SizingMode> { plan.Sizing.Mode };
        var adjusts = new HashSet<StopAdjustOnTp1> { plan.StopAdjust };
        var leaves = new HashSet<LeafOperator>();
        Walk(condition, leaves);
        return new GoldenCoverage(stops, targets, sizings, adjusts, leaves);
    }

    private static void Walk(ConditionNode node, HashSet<LeafOperator> leaves)
    {
        switch (node)
        {
            case ConditionLeaf leaf:
                leaves.Add(leaf.Operator);
                break;
            case ConditionGroup group:
                foreach (var child in group.Children) Walk(child, leaves);
                break;
        }
    }
}

internal sealed record GoldenCase(
    string Name,
    string Csv,
    Func<IReadOnlyList<Ohlcv>, ITradingStrategy> MakeStrategy,
    Func<BacktestConfig> MakeConfig,
    Func<IReadOnlyList<Ohlcv>, WorkspaceState> MakeState,
    Func<IIndicatorService?>? MakeIndicators = null,
    GoldenCoverage? Coverage = null)
{
    public bool IsNoTrade => Name.Contains("no_trades", StringComparison.Ordinal);
    public GoldenCoverage Used => Coverage ?? GoldenCoverage.Empty;
}

internal static class StrategyGoldenCases
{
    public const string Csv15 = "coinbase_BTC_USD_15m_2022-03-15_21.csv";
    public const string CsvJan = "coinbase_BTC_USD_15m_2022-01-20_31.csv";
    public const string CsvDaily = "bitstamp_BTC_USDT_1d.csv";

    private static BacktestConfig FastConfig() => new(WarmupBars: 0, ReplayProfiles: false);

    private static TpLadderRung Rung(TargetSourceKind kind, double closePortion, double multiple = 2.0,
        double percent = 1.0, double fixedPrice = 0.0, double fib = 1.618, string code = "", string comp = "") =>
        new(kind, Multiple: multiple, PercentValue: percent, FixedPrice: fixedPrice, FibLevel: fib,
            ClosePortion: closePortion, IndicatorCode: code, ComponentName: comp);

    private static RiskPlan Plan(StopSource stop, IReadOnlyList<TpLadderRung> ladder, PositionSizing sizing,
        StopAdjustOnTp1 adjust, double minRr = 0.2)
        => new(stop, ladder, sizing, new EntryTrigger(EntryTriggerKind.Immediate),
            MinRewardRiskRatio: minRr, StopAdjust: adjust, NotionalEquity: 10000);

    private static RiskPlan SimpleRisk() => Plan(
        new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.5),
        new[] { Rung(TargetSourceKind.RiskRewardMultiple, 1.0, multiple: 1.0) },
        new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
        StopAdjustOnTp1.MoveToBreakeven);

    private static ConditionLeaf Osc(string id, LeafOperator op, double value = 50, double? value2 = null, int within = 1) =>
        GoldenStrategy.Leaf(id, "GOLDEN_OSC.value", op, value, value2, within);

    private static ConditionLeaf Marker(string id, LeafOperator op, int within = 1) =>
        GoldenStrategy.Leaf(id, "GOLDEN_MARKER.fire", op, within: within);

    private static ConditionLeaf Cloud(string id, LeafOperator op) =>
        GoldenStrategy.Leaf(id, "GOLDEN_CLOUD.top", op);

    private static ConditionLeaf Close(string id, LeafOperator op, double value = 0, int within = 1) =>
        GoldenStrategy.Leaf(id, "CANDLES.body", op, value, within: within);

    private static ConditionGroup And(params ConditionNode[] c) => new("and", LogicOperator.And, c);
    private static ConditionGroup Or(params ConditionNode[] c) => new("or", LogicOperator.Or, c);

    private static GoldenCase Configurable(string name, string csv, OrderSide side, ConditionNode condition,
        RiskPlan plan, Func<BacktestConfig>? config = null, string? levels = null,
        bool cloud = false, bool comp = false)
    {
        return new GoldenCase(
            name,
            csv,
            _ =>
            {
                ILevelService? levelService = levels == null
                    ? null
                    : new LevelService(new ILevelProvider[] { new GoldenLevelProvider(levels) });
                var spec = GoldenStrategy.Spec(name, side, condition, plan);
                return GoldenStrategy.Configurable(spec, levelService);
            },
            config ?? FastConfig,
            data => GoldenState.Build(data, includeComp: comp, includeCloud: cloud),
            null,
            GoldenCoverage.From(plan, condition));
    }

    public static IReadOnlyList<GoldenCase> All()
    {
        var cases = new List<GoldenCase>();

        cases.Add(Configurable("cfg_percent_long_rr_ladder_bne", Csv15, OrderSide.Buy,
            Osc("osc", LeafOperator.CrossesAbove, 50),
            Plan(
                new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.5),
                new[]
                {
                    Rung(TargetSourceKind.RiskRewardMultiple, 0.2, multiple: 1.0),
                    Rung(TargetSourceKind.RiskRewardMultiple, 0.3, multiple: 1.5),
                    Rung(TargetSourceKind.RiskRewardMultiple, 0.2, multiple: 2.0),
                },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.MoveToBreakeven,
                minRr: 1.0)));

        cases.Add(Configurable("cfg_atr_short_percent_tp_none", Csv15, OrderSide.Sell,
            Osc("osc", LeafOperator.CrossesBelow, 50),
            Plan(
                new StopSource(StopSourceKind.AtrMultiple, AtrPeriod: 14, AtrMultiple: 2.0),
                new[] { Rung(TargetSourceKind.PercentOfPrice, 1.0, percent: 1.0) },
                new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 1.0),
                StopAdjustOnTp1.None),
            levels: "risk"));

        cases.Add(Configurable("cfg_swing_long_fixed_tp_trail", Csv15, OrderSide.Buy,
            And(Osc("osc", LeafOperator.GreaterThan, 50), Marker("marker", LeafOperator.Fired)),
            Plan(
                new StopSource(StopSourceKind.BelowSwingLow, LookbackBars: 10),
                new[] { Rung(TargetSourceKind.Fixed, 0.4, fixedPrice: 41000.0) },
                new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 100.0),
                StopAdjustOnTp1.TrailByAtr),
            levels: "risk"));

        cases.Add(Configurable("cfg_fixed_short_next_resistance_bne", Csv15, OrderSide.Sell,
            Or(Osc("osc", LeafOperator.LessThan, 50), Marker("marker", LeafOperator.FiredWithin, within: 1)),
            Plan(
                new StopSource(StopSourceKind.Fixed, FixedPrice: 50000.0),
                new[] { Rung(TargetSourceKind.NextResistance, 1.0) },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.MoveToBreakeven,
                minRr: 0.001),
            levels: "risk"));

        cases.Add(Configurable("cfg_support_short_next_hvn_none", Csv15, OrderSide.Sell,
            And(
                Or(Osc("between", LeafOperator.Between, 20, 80), Osc("low", LeafOperator.LessThan, 10)),
                Marker("marker", LeafOperator.Fired)),
            Plan(
                new StopSource(StopSourceKind.BelowSupport),
                new[] { Rung(TargetSourceKind.NextHvn, 1.0) },
                new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 1.0),
                StopAdjustOnTp1.None),
            levels: "risk"));

        cases.Add(Configurable("cfg_kijun_long_poc_trail", Csv15, OrderSide.Buy,
            And(
                GoldenStrategy.Leaf("crossline", "GOLDEN_FAST.value", LeafOperator.CrossesAboveLine, 50,
                    second: "GOLDEN_SLOW.value"),
                Osc("osc", LeafOperator.GreaterThan, 50)),
            Plan(
                new StopSource(StopSourceKind.BelowKijun),
                new[] { Rung(TargetSourceKind.Poc, 0.5) },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.TrailByAtr),
            levels: "risk"));

        cases.Add(Configurable("cfg_kumo_short_vah_bne", Csv15, OrderSide.Sell,
            And(
                GoldenStrategy.Leaf("crossline", "GOLDEN_FAST.value", LeafOperator.CrossesBelowLine, 50,
                    second: "GOLDEN_SLOW.value"),
                Osc("osc", LeafOperator.LessThan, 50)),
            Plan(
                new StopSource(StopSourceKind.BelowKumo),
                new[] { Rung(TargetSourceKind.Vah, 0.5) },
                new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 100.0),
                StopAdjustOnTp1.MoveToBreakeven),
            levels: "risk"));

        cases.Add(Configurable("cfg_lvn_long_fib_none", Csv15, OrderSide.Buy,
            Osc("osc", LeafOperator.ChangesDirection),
            Plan(
                new StopSource(StopSourceKind.BelowLvn),
                new[] { Rung(TargetSourceKind.FibExtension, 1.0, fib: 1.618) },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.None),
            levels: "risk"));

        cases.Add(Configurable("cfg_component_long_at_component_bne", Csv15, OrderSide.Buy,
            Cloud("cloud", LeafOperator.AboveCloud),
            Plan(
                new StopSource(StopSourceKind.BelowComponent, IndicatorCode: "GOLDEN_COMP", ComponentName: "stopLine"),
                new[] { Rung(TargetSourceKind.AtComponent, 1.0, code: "GOLDEN_COMP", comp: "targetLine") },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.MoveToBreakeven),
            levels: "risk", cloud: true, comp: true));

        cases.Add(Configurable("leaf_cloud_below_inside", Csv15, OrderSide.Buy,
            Or(Cloud("below", LeafOperator.BelowCloud), Cloud("inside", LeafOperator.InsideCloud)),
            SimpleRisk(), cloud: true));

        cases.Add(Configurable("leaf_level_poc_valuearea", Csv15, OrderSide.Buy,
            And(
                Or(Close("abovepoc", LeafOperator.BarClosesAbovePoc), Close("belowpoc", LeafOperator.BarClosesBelowPoc)),
                Or(Close("insideva", LeafOperator.PriceInsideValueArea), Close("outsideva", LeafOperator.PriceOutsideValueArea))),
            SimpleRisk(), levels: "leaves"));

        cases.Add(Configurable("leaf_level_rejects_breaks_wick", Csv15, OrderSide.Buy,
            Or(
                Close("rejects", LeafOperator.PriceRejectsLevel, value: 0.002, within: 1),
                Close("breaks", LeafOperator.PriceBreaksLevel, value: 0.0),
                Close("wick", LeafOperator.WickIntoLvn)),
            SimpleRisk(), levels: "leaves"));

        cases.Add(Configurable("leaf_within_percentile", Csv15, OrderSide.Buy,
            And(
                Or(
                    Osc("gtwithin", LeafOperator.GreaterThanWithin, 90, within: 3),
                    Osc("ltwithin", LeafOperator.LessThanWithin, 10, within: 3),
                    Osc("betweenwithin", LeafOperator.BetweenWithin, 40, 60, within: 3)),
                Or(
                    Osc("pctbelow", LeafOperator.PercentileBelow, 30, within: 10),
                    Osc("pctabove", LeafOperator.PercentileAbove, 70, within: 10))),
            SimpleRisk()));

        cases.Add(Configurable("default_config_daily", CsvDaily, OrderSide.Buy,
            Osc("osc", LeafOperator.CrossesAbove, 50),
            Plan(
                new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 1.0),
                new[] { Rung(TargetSourceKind.RiskRewardMultiple, 1.0, multiple: 1.0) },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.None),
            config: () => new BacktestConfig()));

        cases.Add(Configurable("no_reverse_on_signal", Csv15, OrderSide.Buy,
            Osc("osc", LeafOperator.CrossesAbove, 50),
            Plan(
                new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.5),
                new[] { Rung(TargetSourceKind.RiskRewardMultiple, 1.0, multiple: 1.0) },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.None),
            config: () => new BacktestConfig(WarmupBars: 5, ReplayProfiles: false, AllowReverseOnSignal: false)));

        cases.Add(Configurable("date_window_daily", CsvDaily, OrderSide.Buy,
            Osc("osc", LeafOperator.CrossesAbove, 50),
            Plan(
                new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 2.0),
                new[] { Rung(TargetSourceKind.RiskRewardMultiple, 1.0, multiple: 1.0) },
                new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                StopAdjustOnTp1.MoveToBreakeven),
            config: () => new BacktestConfig(
                WarmupBars: 5,
                ReplayProfiles: false,
                StartDate: new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                EndDate: new DateTime(2020, 12, 31, 0, 0, 0, DateTimeKind.Utc))));

        cases.Add(new GoldenCase(
            "spread_funding_borrow",
            Csv15,
            _ => new MarketLongThenShortStrategy(),
            () => new BacktestConfig(
                WarmupBars: 0,
                ReplayProfiles: false,
                SpreadPercent: 0.001,
                FundingRatePerInterval: 0.0001,
                FundingIntervalHours: 8.0,
                BorrowRateAnnual: 0.05),
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "sizer_risk_percent",
            Csv15,
            _ => new LimitOrderStrategy(quantity: null, stopPct: 5.0),
            () => new BacktestConfig(WarmupBars: 0, ReplayProfiles: false,
                PositionSizer: new RiskPercentPositionSizer(2.0)),
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "sizer_kelly",
            Csv15,
            _ => new LimitOrderStrategy(quantity: null, stopPct: 5.0, metrics: new StrategyMetrics(
                TotalSignals: 12, WinningTrades: 6, WinRate: 0.5, MaxDrawdown: 0.1,
                TotalPnL: 200, SharpeRatio: 0.5, GrossProfit: 600, GrossLoss: 400)),
            () => new BacktestConfig(WarmupBars: 0, ReplayProfiles: false,
                PositionSizer: new KellyPositionSizer()),
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "plain_limit_order",
            Csv15,
            _ => new LimitOrderStrategy(quantity: 1),
            FastConfig,
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "plain_tp_ladder_trail",
            Csv15,
            _ => new TpLadderTrailStrategy(),
            FastConfig,
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "plain_same_side_while_open",
            Csv15,
            _ => new SameSideSignalStrategy(),
            FastConfig,
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "plain_warmup_default_boundary",
            Csv15,
            _ => new WarmupBoundaryStrategy(),
            () => new BacktestConfig(),
            data => GoldenState.Build(data)));

        cases.Add(new GoldenCase(
            "heikin_ashi_signals",
            Csv15,
            _ => GoldenStrategy.Configurable(GoldenStrategy.Spec(
                "heikin_ashi_signals", OrderSide.Buy,
                GoldenStrategy.Leaf("osc", "GOLDEN_SPY.close", LeafOperator.ChangesDirection),
                Plan(
                    new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.5),
                    new[] { Rung(TargetSourceKind.RiskRewardMultiple, 1.0, multiple: 1.0) },
                    new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005),
                    StopAdjustOnTp1.None),
                signalsOnHeikinAshi: true)),
            () => new BacktestConfig(WarmupBars: 5, ReplayProfiles: false),
            data => GoldenState.Build(data, includeBase: false, includeSpy: true),
            GoldenIndicators.CreateSpy));

        cases.Add(Configurable("never_fires_no_trades", Csv15, OrderSide.Buy,
            Osc("osc", LeafOperator.GreaterThan, 1000), SimpleRisk()));

        return cases;
    }
}
