# One strategy system: design

Status: step 3 is built and on local main: runner, simulated broker and adapter; gap B (`OnOrderFilled` called in the backtest and live); gap A (resting limit and stop entries); the two gates; live refusal of a pyramiding limit above 1. Three golden cases moved on purpose and were regenerated with Cody's yes (`plain_limit_order`, `sizer_kelly`, `sizer_risk_percent`). Steps 4 to 6 are open. Step 1 (the gap tests) and step 2 (this document and the accessibility review, section 14) are done. On 2026-12-24 Cody accepted every recommendation in sections 12 and 14.9; both are now decisions.

Date: 2026-12-22. Branch: `att-strategy-design`.

This document records what Cody decided on 2026-12-22 and works out how to build it from what the code does today. A strategy written in the no-code builder, in Pine Script or in C# will all run through one system. This replaces the plan in `docs/PINE_SCRIPT_DESIGN.md` (phase 12) to run Pine strategies through a separate emulator. See "What changes in the Pine plan" below.

## 1. Cody's decisions, 2026-12-22

### 1.1 Fill rules

- The default rules are called **Terminal**. When one bar reaches both the stop and the target, the stop is taken first. Spread, slippage at both ends, funding and borrow are charged.
- **TradingView** rules are a choice made per strategy. The bar path is: the open, then the nearer of the high and the low, then the other one, then the close. TradingView's own order, commission and slippage settings apply. They exist so an imported Pine strategy can be checked against TradingView's own trade list.
- Every result says which rules produced it.

### 1.2 Pyramiding (adding to a position)

- A strategy states its limit. In Pine this is `pyramiding`. C# and the builder have the same setting. Backtests follow it.
- Live, each strategy has a switch, "Allow adding to a position". It is off by default. It is capped by the existing risk limits. Each add is announced.
- If a strategy adds in backtests and the switch is off, Auto mode is refused, with a reason. Example: "This strategy adds up to 3 entries; allow adding to a position to run it live." Suggestion mode still works.
- The limit is never silently capped.

### 1.3 One "Strategies" window

- The layout is the same as the Custom indicators window. Tabs: Builder, Pine Script, C#.
- A list with Open, New, Import and Export sits above the editor, as in the sibling window. Buttons that cannot act stay focusable and give their reason. The groups are "Saved strategies actions" and "Strategy actions".
- Buttons: Check (lists problems with their place, F8 steps through them), Save, Backtest, Run on chart (Suggestion or Auto) and Delete.

### 1.4 The builder is an outline of sentences

It replaces the nested AND/OR tree. The outline holds:

- **Properties.**
- **Conditions.** Each has a name the user gives it. Deeper logic comes from using one name inside another. Conditions never nest.
- **Entries.** Example: "Entry 1: when Long setup, go long, 1 percent of equity, market, at the next bar's open". The "when" part names one condition; "Long setup" is itself a condition such as "all of Trend up, Pullback".
- **Exits, per entry.** A stop from price, ATR, swing or percent. A target ladder with portions. Breakeven after target 1. Trailing. Exit on a condition. Exit after N bars. Reverse on the opposite signal.
- **Limits.** Hours, max daily loss, max drawdown halt, wait after a loss, max trades a day.

Each line is one item and is read as its full sentence. Enter opens it as a short form whose fields are the blanks of the sentence. Add condition, Add entry, Add exit and Add limit start from sentence shapes. Check names problems by place, for example "Entry 1, exit 2: target 2 is below target 1". Section 14 holds the decided widget, keys and wording.

Built strategies stay data. Strategy Lab can still grade, vary, narrate and check them. There is a one-way "Copy as Pine" export.

Existing `strategies.json` nested trees migrate automatically. Section 6 says how. Nothing the user saved is lost.

### 1.5 The core

A strategy gives orders to a broker and can ask about its position.

- Orders: Entry(id, side, quantity?, limit?, stop?), Exit(id, fromEntry, profit/loss/trail, portion), Close(id), Cancel(id), CloseAll, OCA groups.
- Reads: position size, average price, equity, open trades, closed trades.
- The builder, Pine (`strategy.*` maps nearly one to one) and C# all use it.
- Today's `ITradingStrategy` keeps working through an adapter. One signal becomes an entry plus a bracket exit.
- Two brokers. **Simulated** covers backtest and paper, with Terminal or TradingView fill rules. **Live** wraps today's order service and `StrategyPositionManager`, and keeps every refusal, the restart reconciliation and the dead-man's switch.
- One runner loop serves backtest and live. One results model (trades, equity, metrics) serves the results dialog, Strategy Lab and speech.
- Shared strategy properties: capital, default size (fixed, cash, percent of equity, risk to stop), commission, slippage, pyramiding limit, fill on bar close, fill rules.

### 1.6 Features every tab gets

Market, limit, stop and stop-limit entries that wait for their price in backtests too. Several named entries. Adding within the limit. The exits listed above. Cancel. OCA. Close all. The sizing modes. The limits above. Conditions on other timeframes (they already exist). Reading own position, equity and trades.

### 1.7 Build order

1. The gap tests. Done in this branch.
2. This document, plus an accessibility review of the builder outline.
3. The runner and the simulated broker under today's strategies, guarded by golden trade fixtures (being built separately under `AccessibleTrader.Tests/StrategyGolden/`). Every existing case must give identical trades. A change meant to alter trades regenerates the fixtures and says why.
4. The new orders and features, C# first, then Pine `strategy.*` checked against TradingView trade lists.
5. The builder and the Strategies window.
6. The live broker. This needs Cody's go and the trading safety rules.

## 2. The two gaps, shown by tests

Both tests are in `AccessibleTrader.Tests/StrategyDesignGapTests.cs`. Each asserts the correct behaviour. Each was run unskipped and failed for the stated reason. Each is now skipped with the reason "Gap A: fixed in step 3 of docs/STRATEGY_DESIGN.md" (or Gap B). Step 3 or 4 removes the skip. The skip text says step 3. Limit entries that wait for their price are a step 4 feature (section 1.6), so step 3 must either do them first or move the Gap A skips to step 4. See open question 12.

Gap A: the backtester ignores `StrategySignal.OrderType` and `LimitPrice`. Live sends a real limit order to the venue, so the same signal behaves differently in a backtest than live.

- `A_limit_buy_below_a_market_that_never_reaches_it_is_never_filled`. A limit buy at 90 on twenty flat bars that trade only 99 to 101. Failure line: "A limit buy at 90 in a market that only trades 99 to 101 must not fill, but the backtest booked 1 trade(s), first entry at 100."
- `A_limit_buy_the_market_reaches_fills_at_the_limit_not_at_the_open`. A limit buy at 99.5. Failure line: "Assert.Equal() Failure: Values are not within 6 decimal places / Expected: 99.5 / Actual: 100".

Gap B: `ITradingStrategy.OnOrderFilled` is never called by `StrategyEngine` or by `StrategyBacktester`.

- `B_a_strategy_run_by_the_backtester_is_told_about_its_fill`. Failure line: "The backtest filled 1 trade(s) but OnOrderFilled was called 0 time(s)."
- `B_a_strategy_run_live_by_the_engine_is_told_about_its_fill`. It builds a real `EventBus`, a substituted order service that accepts the order, and a `StrategyEngine` in Auto mode. It drives `ExecuteSignalAsync`, checks the order was placed, then publishes an `OrderFilledEvent`. Failure line: "The engine placed the order and the venue reported it filled, but the strategy's OnOrderFilled was called 0 time(s)."

The run summary before skipping was "Failed! - Failed: 4, Passed: 0, Skipped: 0, Total: 4".

One consequence of Gap B. `BaseStrategy` keeps its own record of real fills in `OnOrderFilled` and feeds it to the position sizers (Kelly and others) through `GetMetrics`. That record is never filled today. The sizers only ever see their starting values. Step 3 makes the runner call `OnOrderFilled`. That will change the size a Kelly-sized strategy picks. So step 3 changes trades for any strategy that uses such a sizer. The golden fixtures must show this, and it must be regenerated on purpose. See open question 6.

## 3. Today: what exists and what it becomes

| Piece | File | Today | Becomes |
| --- | --- | --- | --- |
| Backtest loop | `AccessibleTrader.Core/Strategies/StrategyBacktester.cs` | One bar loop: carry accrual, exit check (stop, TP ladder, ATR trail), mark equity, call `OnBar`. A signal fills at the next bar's open with slippage and half the spread. One position per run. Warmup signals dropped. Reverse on signal closes the rest and opens the other way unless `AllowReverseOnSignal` is false. | Retired as a loop. Its fill arithmetic moves into the Simulated broker (Terminal rules). Its public `Run` stays as a thin call into the runner, so Strategy Lab and the dialog keep working. |
| Spec strategy | `Core/Strategies/ConfigurableStrategy.cs`, `Core/Services/Strategies/ConditionEvaluator.cs` | Turns a `StrategySpec` into signals. Has a state machine (Inactive, Armed, Active) with events for setups. Evaluates the condition tree, including Score, Sequence and Not. | Becomes the "builder runner": reads the new outline model and gives orders. The condition evaluator is kept. It evaluates named conditions. Migration (section 6) maps old trees onto it. |
| Risk plan | `Core/Services/Strategies/RiskPlanResolver.cs`, Sdk `RiskPlan` | Turns a plan into stop, a target ladder and a size. Only the Immediate entry trigger is honoured. | Its stop, ladder and sizing logic is reused by the builder runner and the sizing modes. The other entry triggers become real limit or stop entries. |
| Live signal path | `Core/Services/StrategyEngine.cs` | `EvaluateBar` runs managed exits, then `OnBar`, with a per-bar dedup. In Auto mode `ExecuteSignalAsync` refuses a signal with no quantity, asks `PlanEntry`, builds a `TradeSignal` (first target rung only), places it, and records the position. Never subscribes to fills. | Becomes the live runner host. The runner loop replaces its inline logic. It keeps the dedup, the refusals and the announcements. |
| Live bookkeeping | `Core/Services/Strategies/StrategyPositionManager.cs`, `IStrategyPositionManager.cs` | One position per instance. Walks each closed bar against it and sends reduce-only market exits. Subscribes to `OrderFilledEvent`. Persists positions and reconciles on restart. | Becomes the core of the Live broker. It must grow from one position per instance to several named entries (needed for pyramiding). Reconcile and persistence are kept. |
| Exit rules | `Core/Services/Trading/ManagedExitRules.cs` | `StopHit`, `TargetHit`, `CloseQuantity`, `BuildLadder`, `StopAfterFirstTarget`, `AtrTrailStop`, `TrailAtrSeries`. Shared by backtest and live. | Kept as is. Both brokers call it. This is what keeps backtest and live from drifting on the exit math. |
| Gap fill | `Core/Services/Trading/BarFill.cs` | `Price`, `StopExit`, `TargetExit`: fill at the level, or at the open if the bar gapped through it. | Kept. Both fill rule sets use it. |
| Causality probe | `Core/Strategies/Scripts/ScriptStrategyCausalityProbe.cs` (and its tests) | Runs a script strategy and compares emitted orders with prefix, suffix and determinism checks. | Kept, and extended to compare the new order stream. A strategy that peeks ahead would give different orders on a shorter history. |
| Sandbox | `AccessibleTrader.ScriptSandbox`, `OutOfProcessStrategy`, `WorkerDispatcher` | Runs script strategies in another process. Sends history a little at a time. Already forwards `OnOrderFilled` over the pipe. | Kept. The pipe gains the new calls (orders out, position reads in). Gap B is already handled on this side. |
| Library | `Core/Services/Strategies/JsonStrategyLibrary.cs`, `StrategyBundle` (`.atstrat`) | Stores `strategies.json`. Quarantines a corrupt file. Moves retired built-ins out. | Stores the new model. Reads the old shape and migrates. The bundle format gains a version field. |
| Strategy Lab | `AccessibleTrader.StrategyLab`, `LabRunner` | Runs specs through `IConfigurableStrategyFactory`: Run, Diagnostic, SpecVariants, StrategyBattery, Combo, ComboSweep, walk-forward. Reads specs as data. | Same, over the new model. This is why builder strategies stay data. Variants change named values (a threshold, a multiple). |
| UI | `StrategyModal.razor` (tabs library, build, active, bt, lab, custom), `ConditionTreeEditor.razor`, `CustomScriptsModal.razor`, `StrategyLibraryFacade`, `StrategyModalCoordinator`, `EditableStrategySpec`, `StrategySpecNarrator`, `StrategySpecValidator`, `ConditionTreeChecks`, `SignalCatalog` | One large modal with a nested tree editor. | The new Strategies window (step 5). `SignalCatalog` stays. It lists only components that are causal and computable. `StrategySpecNarrator` and `StrategySpecValidator` are rewritten for sentences. |
| Sizers | `IPositionSizer`, `KellyPositionSizer`, `FixedSizePositionSizer`, `RiskPercentPositionSizer` | A sizer gets the strategy's metrics and a signal and returns a size. | Kept. Become the "default size" property modes. |
| Safety | `DeadMansSwitchService` (`Core/Services/Trading`), the order service refusals | Live only. | Untouched. The Live broker sits behind them. |

### Things in today's code the design must live with

- The backtester checks the stop on the very bar that opened the trade. Live cannot do that, since a position opens at the next bar. The Simulated broker keeps this for Terminal rules (golden trades must not change). TradingView rules do not do it.
- The live exit is a market order sent when a bar closes. The backtest fills at the level, or at the open on a gap. So live and backtest already differ in exit price. Nothing in this design makes the live exit a resting order. That is a decision for Cody (open question 8).
- `StrategySpec.Side` is one side per spec. A reversal strategy is two specs today. The new model has several entries, each with its own side.
- `EntryTrigger` kinds other than Immediate are stored but ignored by the resolver and the setup machine only partly uses them. Migration must not pretend they worked. Section 6 says what it does.
- `ConditionEvaluator` used to read the chart's own series for a higher-timeframe leaf when no timeframe service was given (Strategy Lab). Fixed 2026-12-24 after step 3 (decision 9): such a leaf is now false and records why. No Lab number moved, because no catalogue spec names a timeframe (a test pins that). The Lab still cannot test higher-timeframe leaves; giving it a timeframe service built from its own snapshots is a separate job.

## 4. The contracts

These are proposals. Names can change in step 3 or 4. Where each one lives matters more than its spelling.

Sdk (`AccessibleTrader.Sdk`) is public. Plugin and script authors see it. Keep it small and stable. Core (`AccessibleTrader.Core`) is private and free to change.

### 4.1 Orders (Sdk)

```csharp
public enum OrderKind { Market, Limit, Stop, StopLimit }

public sealed record EntryOrder(
    string Id, Side Side, double? Quantity,
    double? Limit, double? Stop,
    string? OcaGroup = null, string? Comment = null);

public sealed record ExitOrder(
    string Id, string FromEntry,
    double? ProfitPrice, double? LossPrice,
    TrailSpec? Trail, double Portion = 1.0,
    string? OcaGroup = null);

public sealed record TrailSpec(double? ActivationPrice, double? OffsetPrice, double? AtrMultiple, int AtrPeriod = 14);

public sealed record CloseOrder(string Id, double Portion = 1.0);
public sealed record CancelOrder(string Id);
// CloseAll is a method on the context, not a record.
```

A null quantity means "use the strategy's default size property". Limit and Stop both set means stop-limit. Neither set means market.

### 4.2 What a strategy can read and do (Sdk)

```csharp
public interface IStrategyContext
{
    // Doing
    void Entry(EntryOrder order);
    void Exit(ExitOrder order);
    void Close(CloseOrder order);
    void Cancel(CancelOrder order);
    void CloseAll(string? comment = null);

    // Reading (values are as of the bar being processed; never ahead)
    double PositionSize { get; }          // signed, + long, - short
    double AveragePrice { get; }
    double Equity { get; }
    int OpenTradeCount { get; }
    IReadOnlyList<TradeInfo> OpenTrades { get; }
    IReadOnlyList<TradeInfo> ClosedTrades { get; }
    StrategyProperties Properties { get; }
}

public interface IRunnableStrategy
{
    StrategyProperties Properties { get; }
    void OnBar(IStrategyContext context, MarketState market);
    void OnFill(IStrategyContext context, FillInfo fill);   // replaces OnOrderFilled
}
```

Today's `ITradingStrategy` stays. The adapter (section 5) wraps it as an `IRunnableStrategy`. `OnOrderFilled` on the old interface is fed from `OnFill`. That closes gap B for every strategy kind.

### 4.3 Strategy properties (Sdk)

```csharp
public enum SizeMode { FixedQuantity, FixedCash, PercentOfEquity, RiskToStop }
public enum FillRules { Terminal, TradingView }

public sealed record StrategyProperties(
    double Capital = 10000,
    SizeMode SizeMode = SizeMode.RiskToStop,
    double SizeValue = 1.0,
    double CommissionRate = 0,
    double SlippagePercent = 0,
    double SpreadPercent = 0,
    int PyramidingLimit = 1,
    bool FillOnBarClose = false,
    FillRules FillRules = FillRules.Terminal);
```

It overlaps with today's `BacktestConfig`. `BacktestConfig` keeps the things that belong to a run and not to a strategy: the date range, warmup bars, funding and borrow rates, the replay profiles and the diagnostic folder. The strategy's own properties win over the run's where both exist, and the result records the values used. A `PyramidingLimit` of 1 is today's behaviour.

### 4.4 The broker (Core)

```csharp
internal interface IStrategyBroker
{
    void Submit(EntryOrder order);
    void Submit(ExitOrder order);
    void Submit(CloseOrder order);
    void Cancel(string id);
    void CloseAll();

    // Called by the runner once per bar, in a fixed order (section 7).
    IReadOnlyList<FillInfo> ProcessBar(Bar bar, BarContext context);

    BrokerSnapshot Snapshot { get; }
}
```

Two implementations. `SimulatedBroker` is pure and deterministic. `LiveBroker` talks to the order service and `StrategyPositionManager`. Both are in Core, not Sdk, because strategy authors never see a broker.

### 4.5 Fill model (Core)

```csharp
internal interface IFillModel
{
    // The path the price takes inside one bar.
    IReadOnlyList<double> Path(Bar bar);
    // Whether a resting order is touched, and at what price it fills.
    FillResult? TryFill(PendingOrder order, Bar bar, double previousClose);
    double ApplyCosts(FillResult fill, StrategyProperties props);
}
```

`TerminalFillModel` and `TradingViewFillModel`. Section 7 lists the exact rules for each.

### 4.6 Results (Sdk)

```csharp
public sealed record TradeRecord(
    string EntryId, string ExitId, Side Side,
    DateTime EntryTime, double EntryPrice,
    DateTime ExitTime, double ExitPrice,
    double Quantity, double Pnl, double Commission,
    double Carry, double R, string ExitReason);

public sealed record StrategyResult(
    FillRules RulesUsed, StrategyProperties PropertiesUsed,
    IReadOnlyList<TradeRecord> Trades,
    IReadOnlyList<EquityPoint> Equity,
    StrategyMetrics Metrics,
    IReadOnlyList<string> Notes);   // e.g. "Entry 3 was skipped: pyramiding limit 2"
```

Today's `BacktestResult` and `BacktestTrade` map onto it. Today's rows are exits sharing a `PositionId`, and metrics are per position. The new `TradeRecord` is per exit too, grouped by `EntryId`, so the metrics can still be per position. `BacktestResult` stays as the shape older callers see, built from `StrategyResult`, until all callers move.

### 4.7 The runner (Core)

```csharp
internal sealed class StrategyRunner
{
    StrategyRunner(IRunnableStrategy strategy, IStrategyBroker broker, RunnerOptions options);
    // Backtest: feed history. Live: feed one closed bar at a time.
    void OnBar(Bar bar, MarketState market);
    StrategyResult Result { get; }
}
```

One loop for both. Per bar, in this order: broker processes the bar (fills, stops, targets, trails, carry), the runner marks equity, the strategy's `OnBar` runs and gives orders, the broker queues them. Orders given on bar N are eligible to fill from bar N+1 (or at the close of bar N if `FillOnBarClose`).

## 5. The adapter: today's signal as orders

The adapter makes every existing strategy and built-in run unchanged. The golden fixtures decide whether it is exact. The mapping below is what the adapter must reproduce.

| Today's field | Becomes |
| --- | --- |
| `Side`, `Quantity` | One `EntryOrder` with id `"signal"` (Market) and the same quantity. A null quantity goes to the sizer, as today. |
| `OrderType` Market | Market entry, fills at the next bar's open, adverse by slippage plus half the spread. Identical to today. |
| `OrderType` Limit with `LimitPrice` | A limit entry that waits. This is NEW. Today it is treated as market (gap A). A strategy that sends a limit signal changes its trades. See below. |
| `StopLoss` | `ExitOrder.LossPrice` on the entry. The initial stop is kept for R, as today (`openInitialStop`). |
| `TakeProfit` alone | `ExitOrder.ProfitPrice`, Portion 1. |
| `TpLadder` and `TpClosePortions` | One `ExitOrder` per rung, each with `Portion` from `TpClosePortions`, built with `ManagedExitRules.BuildLadder` so the rung sizes and rounding are today's. All rungs sit in one OCA-like group with the stop, so the stop covers whatever is left. |
| `StopAdjust` MoveToBreakeven | When the first rung fills, the stop moves to the entry price, using `StopAfterFirstTarget`. |
| `StopAdjust` TrailByAtr, `TrailAtrPeriod`, `TrailAtrMultiple` | After the first rung, the stop becomes a trail from `AtrTrailStop`, which only ratchets. The ATR series comes from `TrailAtrSeries`. |
| Opposite-side signal while a position is open | `Close` of the position, then the new `Entry`, both at the same next open. Today's reverse. |
| Same-side signal while a position is open | Today: the backtester also closes and reopens at that open (it treats any signal as a reverse). Live: `AlreadyOpen`, stop and targets re-armed, no add. With `PyramidingLimit` 1 the adapter must reproduce BOTH, which differ from each other. See below. |
| `AllowReverseOnSignal` false | The adapter drops incoming signals while a position is open, as today. |
| Warmup | The runner drops entries during warmup bars, as today. |
| Last bar | The runner closes what is left at the last close with reason "End of data", as today. |

### What cannot map exactly

1. **Same-side signal while in a position.** The backtester and the live engine disagree today. The backtester closes and reopens. Live keeps the position and only re-arms. The adapter cannot reproduce both with one rule. Recommendation: keep the backtest behaviour inside the Terminal backtest broker and the live behaviour inside the Live broker, behind one explicit adapter setting `SameSideSignal = CloseAndReopen | RearmOnly`, so the golden trades stay identical and the difference is written down and spoken in the results ("Rules: terminal, same-side signal reopens"). Plan to remove the difference later, with Cody's say.
2. **A limit signal.** Gap A. Every existing limit-type signal will trade differently once limit entries wait. Golden cases with a limit signal must be regenerated. No built-in or builder strategy sends one (open question 3), so only hand-written test and user strategies move.
3. **The entry bar's own stop check.** Today the backtester checks the stop on the bar after the fill decision is made, which for a market entry at the next open means the stop can be tested on the fill bar itself. The adapter keeps this under Terminal rules. It is wrong for live and for TradingView.
4. **Partial rungs and rounding.** `CloseQuantity` rounds. A ladder of three on a tiny quantity can close a rung as zero. The adapter must use the same rounding. Any new broker that sizes portions its own way will drift.
5. **Funding and borrow.** Today they are charged into the exit row that closes the quantity, in proportion. The new `TradeRecord.Carry` does the same. A Pine strategy under TradingView rules has no funding. That is not an adapter issue.
6. **`OnOrderFilled`.** The adapter now calls it (gap B). That is a change, not a copy. See section 2.

## 6. Migration of saved builder strategies

Goal: every strategy in `strategies.json` opens in the new builder and produces the same trades. Nothing the user saved is lost.

The outline model, its migration and the old-tree round trip exist in code in `AccessibleTrader.Core/Strategies/Outline/` (`StrategyOutline.cs`, `OutlineMigrator.cs`, `OutlineConditionEvaluator.cs`, `OutlineChecker.cs`); reading and writing `strategies.json` in the new form also exists (2026-12-25): `JsonStrategyLibrary` writes `{ "format": 2, "strategies": [...] }` with enums as names, reads the old array shape once (copying the file byte for byte to `strategies.pre-outline.json` first, only if that copy does not exist, and checking the copy), keeps a spec that cannot be migrated as an outline with no entries, a "Not migrated" note and the original JSON, and quarantines a file with a higher format or one it cannot read. If the copy fails the file is not rewritten and Save refuses until a Reload makes the copy. `IOutlineLibrary` is the outline view and `IStrategyLibrary` stays as a cached spec projection of the same library. `ToSpec(Migrate(spec))` equals the spec as JSON for the golden cases, the catalogue and the hand-made shapes.

### 6.1 Rules

1. The spec's side becomes the side of one entry named "Entry".
2. The top group of the condition tree becomes a condition named "Entry condition". It is the entry's "When" part.
3. Every nested group becomes its own named condition, named "Entry group 1", "Entry group 2" and so on (generated names follow the same naming rule as typed ones: no comma, colon or semicolon). The parent uses the child by name. A group inside a group inside a group becomes three named conditions, each pointing at the next. Nesting is gone, the logic is the same.
4. Each leaf keeps its signal id, its settings and its weight. Leaves stay inside the condition that held them.
5. The logic words map as follows. They were checked against `ConditionEvaluator.EvaluateNode` and `EvaluateSequence` on 2026-12-22.
   - And: "all of". Or: "any of".
   - Not: the evaluator computes Not of the And of its children, so a Not with several children becomes "not all of" (true unless every one is true). A Not with one child becomes "none of" with that one member. Writing "none of" for several children would say something different from what ran.
   - Score with a threshold: "at least N points among", each member's points kept. A leaf's points count only when above 0 (`Math.Max(0, Score)`).
   - Score with no threshold: the evaluator fires when the points of the true leaves add up to more than 0. That is not "any of" when a leaf has 0 points. It becomes "more than 0 points among", with the points kept, so a 0-point member still never fires it.
   - Points inside a nested group under Score: the evaluator adds the points of every true leaf in the nested group even when the group itself is false. A migrated member that is a named condition must therefore count "the points of its true signals", not "its points if it is true". The new evaluator keeps this for migrated strategies, and the condition's note says so; whether new strategies keep it is open item 9 in section 14.9.
   - Sequence: the evaluator walks back from the current bar. The last step must fire within its own count of bars ending at the current bar. Each earlier step must fire within its own count of bars ending the bar before the step after it. A count of 0 means 1. So the sentence is "in this order: A at most 5 bars before B, B at most 3 bars before C, C within the last 2 bars". A group inside a Sequence makes the evaluator return false every time; migration keeps such a strategy, marks the condition "Never true: a group inside a sequence", and Check lists it.
   The new outline must be able to say all of these, and section 14 gives the shapes.
6. The risk plan becomes the entry's exits: the stop source, the ladder with portions, the breakeven or trailing setting, and the sizing mode. The minimum reward-to-risk becomes a limit sentence "Skip trades below N to 1 reward to risk" if the new model keeps that gate (open question 10).
7. `ExecutionMode`, the dates and "auto activate" go to Properties. Signals on Heikin Ashi goes to Properties.
8. A non-Immediate entry trigger: the old setup machine used these only in part, and the resolver ignored them. The migration keeps the value in a note on the entry ("The old strategy asked for entry on pullback; this was never applied.") and sets the entry to market, which is what ran. Migrated results therefore match the old backtest. Notes are heard in the line's Space detail and as "Note" lines (not problems) in Check. The user can then choose a real limit entry.
9. Roslyn source strategies move across unchanged to the C# tab. The `Provenance` field is kept.

### 6.2 Safeguards

- The migration never overwrites. It writes the new file next to the old one. The old `strategies.json` is copied once to `strategies.pre-outline.json` and left alone.
- Each migrated strategy carries a test run. On the first load the app backtests the old spec through the old path and the new through the new, on a fixed history held in the test suite, and the golden suite asserts equal trades for every shipped example. A user's own strategy cannot be tested this way at load time without a history. Instead the migrated strategy is marked "Migrated. Run a backtest to compare." until the user does so, and the old spec stays readable from the backup.
- A migration that cannot map something keeps the old text in a note on the strategy and is flagged by Check as "Not migrated: ...". It does not drop it.

### 6.3 Proof

- A round-trip test: for each tree shape (And, Or, Not, Score, Sequence, nesting three deep, every leaf kind), migrate, run both versions on the same bars and assert equal trades.
- The sabotage for it: change the migration of Not or of nesting and watch the test go red.

## 7. Fill model rules

Each list is in the order the checks run inside one bar. A bar is open, high, low, close, with the previous close known.

### 7.1 Terminal (the default)

Matches today's backtester, so the golden fixtures hold.

1. Carry (funding and borrow) accrues for the bar for the open position.
2. Exits on the open position are checked against this bar.
   - The stop is checked first. If the bar gapped through the stop (the open is beyond it), the fill is the open (`BarFill.StopExit`). Otherwise it fills at the stop price. Both include slippage and half the spread against the trader.
   - Then the target rungs, in order. A gap through a target fills at the open (`BarFill.TargetExit`). Otherwise at the target price.
   - If one bar reaches both the stop and a target, the stop wins. This is the pessimistic rule. All the remaining quantity goes at the stop.
   - After the first rung fills, the stop moves (breakeven or trail). The moved stop is not tested again on the same bar. This is today's behaviour.
   - Then the ATR trail is checked, if one is active.
3. Equity is marked at the close.
4. The strategy's `OnBar` runs and gives orders.
5. Orders given on bar N: a market entry fills at the open of N+1, adverse by slippage plus half the spread. Warmup bars drop entries. With `FillOnBarClose` set the fill is at the close of bar N instead.
6. A resting limit or stop entry (NEW) waits. Each later bar:
   - Limit buy: it fills if the low is at or below the limit. If the bar opens at or below the limit (a gap through it), it fills at the open, which is better than the limit. Otherwise it fills at the limit. A limit sell is the mirror.
   - Touch versus through: a bar that only touches the limit exactly does fill under Terminal rules, at the limit price. (TradingView needs the price to trade through it by a tick on some data. Terminal chooses the plain rule.) This is open question 4.
   - Stop buy: fills if the high reaches the stop. If the bar opens above it, it fills at the open. Slippage and spread are added, since a stop becomes a market order. A stop sell is the mirror.
   - Stop-limit: the stop triggers first. The limit then rests, and may fill on the same bar or a later one under the limit rule.
   - A limit fill takes no slippage, only commission. A limit order is a price promise. The half spread is charged only if the venue's model says the book is crossed. Terminal charges the half spread on market and stop fills only. This is open question 5.
   - Orders that are not filled stay until cancelled, or until their time limit, or until the next signal of the adapter replaces them.
7. If a pending entry and an exit on the same bar both can fill, exits go first. A new entry cannot fill and be stopped out in the same step inside Terminal, except the entry-bar stop check kept for market entries (section 5, item 3).
8. Costs: commission on every fill (entry and exit). Slippage and half the spread at both ends for market and stop fills. Carry apportioned to the exit rows by the quantity they close.
9. Pyramiding: an entry on the side of the open position adds to it if the count of open entries is under `PyramidingLimit`. Beyond it the order is ignored and noted in the result ("Entry 3 was skipped: pyramiding limit 2"). The id need not be new: TradingView's own reference example for `strategy.opentrades.entry_price` enters "Long" repeatedly with `pyramiding = 2` and averages two open trades both named "Long". (Corrected 2026-12-24 in step 4; this line said a repeated id added nothing.) A close or exit naming that id covers every open entry with it.
10. OCA: when one order in a group fills, the others in the group are cancelled. A group may also reduce, as TradingView does. That is a TradingView feature only.
11. The last bar: whatever is open closes at its close with reason "End of data".

### 7.2 TradingView

Used to check an imported Pine strategy against TradingView's own trade list. It follows the Strategy Tester's published rules. Where the published rules are not clear, captured TradingView trade lists decide, and this list is corrected (items 14 to 19 came that way).

1. The bar path. TradingView assumes: open, then whichever of high and low is nearer the open, then the other, then the close. If the open is closer to the high, the path is open, high, low, close. Otherwise open, low, high, close.
2. Orders that are waiting are tested along that path. The first order whose price the path reaches fills first. So a stop and a target on the same bar are decided by the path, not by "stop first".
3. A market order given on bar N fills at the open of bar N+1. With `FillOnBarClose` (`process_orders_on_close`) it fills at the close of bar N.
4. A limit order fills at the limit price, or at the open if the open is better (gap). A stop order fills at the stop price, or at the open if the open is worse (gap). Stop-limit works in two steps.
5. Slippage is a number of ticks, not a percent. It applies to market and stop orders (and the stop leg of stop-limit), against the trader. It does not apply to limit orders.
6. Commission is per order, percent or fixed per contract or per order, as TradingView lets the script set it. The properties record must therefore hold the commission kind, not only a rate. `StrategyProperties.CommissionRate` in section 4.3 is Terminal's shape. The TradingView shape needs `CommissionKind` and `SlippageTicks`. Added in step 4. Open question 7.
7. There is no spread, no funding and no borrow under TradingView rules.
8. Pyramiding follows the script's setting: `pyramiding = N` allows N open entries, and 0 (the default) allows one. `strategy.entry` while a position is open in the same direction adds only if the limit allows, whether or not the id is new. In the opposite direction, it reverses (it closes the position and opens the other way in one step), unless the script uses `strategy.order`.
9. `strategy.exit` creates a stop or limit (or trail) for the entry named in `from_entry`. An exit placed on bar N is active from bar N+1, or from the same bar if the entry fills on that bar and the exit was in the same call (TradingView's own rule, to be confirmed by a captured trade list).
10. `strategy.close` and `strategy.close_all` are market orders for the next open.
11. `strategy.cancel` and `strategy.cancel_all` remove waiting orders.
12. OCA groups: `cancel` cancels the others on a fill, `reduce` reduces the others by the filled size, `none` does nothing.
13. Margin calls and the "calc on every tick" and "calc on order fills" settings are not in the first version. A strategy that sets them is refused with a reason when it is imported. They are listed so they are not forgotten.

**Learned from TradingView's own trade lists (2026-12-25).** Five scripts and five probes on `BITSTAMP:BTCUSD` 4 hour, compared trade by trade (see `AccessibleTrader.Tests/Fixtures/PineStrategyConformance/*/comparison.txt`; the probes p1 to p4 are in the gitignored `strategy-lab-data/pine-bank/conformance/probes/`). These rules are built and agree with every closed trade (5,560 in all; the only differences left are trades TradingView still held at capture, valued at the live price):

14. Prices sit on the symbol's tick. Market fills, gap fills and targets round to the nearest tick (a half up). A resting limit entry rounds to its price or better: a buy limit down, a sell limit up (probe p7: buy limits at cent levels, 27 trades). A resting stop rounds against the trader: a buy stop up, a sell stop down, a trailing stop included; that rounding also decides whether the bar reached the stop. A stop level in ticks is measured from the rounded entry. Prices are 32-bit floats there: a stop within float precision of a whole tick sits on it (a long trailing 1 under a 69438.99 high, 69438.9921875 as a float, exits at 69438; under 61969.99, 61969.98828125, at 61968). A trail activates when the price rounded to the nearest tick reaches the activation (a 64657.92 high starts a 64658 trail), and its best price is then the activation or the real high, whichever is better. (Probe p3: 1,158 long and 1,151 short trail trades.)
15. Percent-of-equity size is taken on the bar the order was given on: equity (realised result, entry commissions paid, open profit at that close) times the percent, less a cash-per-order commission, divided by that bar's close rounded to the tick, then rounded down to six decimals. The fill price plays no part. With slippage the close first moves by it against the trader, up for a buy and down for a sell (probes p8a, p8b, p8d: 1,309 sizes each). A resting entry sizes at its fill price, which has any slippage in it (not probed).
16. With `margin_long` or `margin_short` at 100, an entry whose size at the fill price costs more than the equity not already held on that side is not opened. At 0 it always opens. v6 defaults to 100, v5 and older to 0 (a v5 probe with no margin took all 123 entries; with 100 it took 71).
17. A trade's commission is its entry's share plus its exit's. A cash-per-order close that ends several entries is one order, split across them by quantity. A reversal is one order too, of the closing quantity plus the new entry's: its commission is split across the closed trades and the new entry by quantity (closing 3 and opening 1 at 5 per order: 3.75 and 1.25). (Probe p4, 1,866 trades.)
18. A market order in an OCA cancel group does not cancel its sibling: both fill at the open, and the second reverses the first. Resting orders are still cancelled when a sibling fills.
19. Exit rows are named: a `strategy.exit` by its comment, else its id; a `strategy.close` by its comment, else "Close entry(s) order <id>"; a `strategy.close_all` by its comment, else "Close position order"; a reversal by the entry's id.
20. A `strategy.close_all` given on the same bar as an entry that reverses the position does nothing: the entry fills first and closes the position itself (under its id, in its one order). Beside an entry on the same side it is not seen in any list; ours closes first, as the Terminal rules do.
21. **Loss limit for the day (`strategy.risk.max_intraday_loss`, built 2026-12-25).** Equity is the capital plus closed result plus open profit at the price looked at. The day is the calendar day in the day zone (the symbol's time zone for Pine, UTC otherwise; settable on the broker). The first bar of a day takes its base: the equity at that bar's open, an open position marked at the open. The limit is the cash value, or the percent of THAT day-start equity (not the day's peak). Nothing is checked on a day whose base is not above zero. Check A: at every point of the bar's path (open, the nearer extreme, the farther, close) while a position is open, if base minus equity at that price reaches the limit, everything closes at that point's price (to the tick) and the day is halted. Check B: at every exit fill (a stop, a target, or a reversal or close filled at the open), if base minus the closed equity as it stood BEFORE that fill's result was booked reaches the limit, the day is halted; a reversal's new position is closed at once at the same price with no result. A fill at the open of the day's first bar skips check B. A halted day cancels waiting entries and drops every entry given on it (a signal raised on the halted day does not fill the next morning); the next day trades again. The exit row is named "Close Position (Max intraday Loss)" under the TradingView rules. Under the Terminal rules the path points are the ones that rule set already uses for stops and targets: the open (after the market fills), the extreme that hurts the position (low for a long, high for a short), and the close; the reason reads "Closed: daily loss limit reached". Agreed with TradingView's own trade list on every closed trade of five probes (cash, percent, with stops, long and short, small capital).
22. **Drawdown limit (`strategy.risk.max_drawdown`, built 2026-12-25).** The peak is the highest CLOSED equity so far, starting at the capital; open profit is not counted. After every closing fill, if the peak minus the closed equity reaches the limit (cash, or the percent of the peak), everything closes at that fill's price (a reversal's new position closes at once, no result), waiting orders are cancelled and the run takes no more orders for good. Named "Close Position (Max Drawdown)" under the TradingView rules, "Closed: drawdown limit reached" under Terminal. Agreed with TradingView on every closed trade of two probes. Both probes stop on a reversal fill at the open; applying it to every closing fill (stops, targets, plain closes) is our reading, not seen.
23. **Zero equity with a percent-of-equity limit.** When closed equity is at or below zero and a risk limit given in percent of equity is set, what is open closes at the close of the next bar and the run takes no more orders. An order already waiting still fills at the next open (TradingView's list shows this: the entry opens and the loss limit closes it in the same bar). The exit name "Close Position (Equity at or below zero)" is OUR wording, not seen (TradingView's row for it was the loss limit's). Not applied to percent sizing without a risk limit (unverified, unchanged).

Not settled by the data: whether the float closeness in item 14 is relative (as built) or a fixed part of a tick (every probe used tick 1 at 47,000 to 85,000, where the two agree); a `strategy.close_all` beside an entry on the same side.

**Learned from probes s1, s2 and p5 (2026-12-26, Pine phase 12).** Written for these rules and the statistics; s1 and s2 plot the statistics on every bar, p5 runs both close rules (fixtures `06-statistics` to `09-close-entries-fifo`).

24. `close_entries_rule = "FIFO"` (the default): a `strategy.close` or an exit leg that names one entry works out its size from that entry, but the contracts come off the oldest open trades first, whatever their names. `"ANY"`: from the named entry's trades. Any other value is refused. A Pine strategy keeps its rule under the Terminal rules too (`StrategyProperties.CloseOldestFirst`); C# and outline strategies close from the named entry.
25. Open profit, and every statistic, marks at the close rounded to the tick (77331.01 counts as 77331).
26. Percent-of-equity size (item 15) divides by the price grown by a percent commission, so the entry's commission fits: 30% of 100,000 at 42,335 with 0.05% buys 0.708279, not 0.708633. Every market order filling at one open is sized from the account as it stood before the first of them fills (an "S" that reversed and an "L" given beside it both sized 0.442712). A cash-per-contract commission is paid on every unit, so it adds to the price in this sum (probes p8c and p8e). `strategy.default_entry_qty` sizes the same way, with no slippage, having no side.
27. `strategy.entry` given again with the id of a market entry that is still waiting modifies it. Against a position on the other side the modified order only takes its own size off it, oldest trades first; it does not reverse. Larger than the position, the rest opens on its side (probe p6: a 2.5 "L" against a 1 short opened 1.5).
28. The pyramiding limit is checked when the entry is given: one on a side already at the limit is dropped, even when another order on the same bar reverses the position before it would fill. A `strategy.close` given for an entry that has not filled yet (given on the same bar, say) does nothing, even once that entry fills.
29. The account's drawdown and run-up (`strategy.max_drawdown`, `max_runup`, their percents): a peak and a trough start at the capital. At each fill, with the realised equity after it (entry commissions of open trades paid) and the open trades marked at the fill price, the peak takes the larger of itself and the realised equity less any open loss, the trough the smaller of itself and the realised equity plus any open gain. The equity is marked at each point of the bar path (item 1), on the tick, as the price reaches it, with the realised equity and the trades as they stand then: a short closed by a limit on the way down still counts at the high it passed first, and a trade that filled inside the bar counts only at the points after its fill (probes p6 and p7). A fill at the close (orders processed on the close) is a point too, shown on the next bar. The drawdown is the peak less it, the run-up it less the trough, and each keeps its largest value. The drawdown percent is of the peak, the run-up percent of the equity at that point. The contracts-held maxima are taken at the end of each bar.
30. A trade's run-up and drawdown: the furthest the price went for and against it from the entry price, over the whole bars it was open before its exit bar (high and low on the tick) and, on its exit bar, along the bar path (item 1) up to the exit price. Drawdown = that adverse move times the quantity plus the entry commission; run-up = the favourable move times the quantity less the entry commission, never below zero. A trade that opens and closes at the same open is zero for both (with slippage, not probed). A trade filled at the close (orders processed on the close) has its fill price for its first point, so one that never went against it from there has its entry commission for a drawdown (probe p7, 43 trades). Missing trades read 0 for these and for `profit_percent`. Percents are of what the trade cost to open: quantity times entry price plus the entry commission. An open trade's `profit_percent` includes the commission of closing it at the mark.
31. `grossloss` includes the open trades' entry commissions; `avg_*` are over closed trades (`na` with none); `openprofit_percent` is open profit over equity. `margin_liquidation_price`, with cost = the open trades' quantity times entry price and equity = capital plus closed result: for a long (cost minus equity) / (quantity times (1 minus margin)), rounded down to the tick (`na` at a margin of 100); for a short (equity plus cost) / (quantity times (1 plus margin)), rounded up; plainly, not with item 14's float closeness; `na` when flat or the margin is 0. Only margins 0 and 100 are accepted from a script, so only the short at 100 is probed. `default_entry_qty(price)` sizes from the price rounded to the tick.

**Learned from probes p6, p7 and p8a to p8e (2026-12-26).** Each plots the statistics on every bar; all their closed trades and plotted values agree but the one difference in item 35 (fixtures `10-fills-inside-the-bar` to `16-default-entry-qty`).

32. An entry's reversal is sized when it is given: a position on the other side then (as the market entries already waiting will leave it) is added to the order, and the order is not resized when the position changes before it fills. A limit "L2" given while flat is a plain buy of its size that takes that much off a short opened later; given while short 1, it fills as its size plus 1 even after another entry has reversed the short. It reverses only when the position it meets is the one it was given against (probes s1, s2, p7). Resting entries already waiting are not counted in the position (not probed).
33. A reversal's commission: only a cash-per-order commission is shared out between the closed trades and the new entry by quantity; a percent or per-contract commission is already in proportion (p6: 1.5 contracts at 2 a contract paid 3 to get in).
34. Under first in, first out (item 24), an exit for the whole of one entry fills its entry's own quantity, whichever trades it takes it from, capped at the whole position. When other exits close its trade first, it keeps working while the position lasts until its own quantity is filled; one whose own quantity is spent takes nothing more (probe p7 trade 346: "XL" took all of "L2", then L2's "XL2" closed the rest of "L").
35. Known difference: once the equity is below zero, TradingView still gives a `max_runup_percent` (75.83 at p7's 2025-02-10 08:00) that no formula of the run-up, the equity, the peak or the trough tried reproduces; the terminal keeps the percent it had. Every other value matches on every bar.

Not probed: whether exit limits round to their price or better as entry limits do (item 14); resting entries in item 32; a flat position with an opposite entry waiting.

### 7.3 What both do the same

- Orders never see the bar they are decided on. This is the causal rule, and the causality probe checks it.
- A gap fills at the open, not at the missed level.
- Results name the rules. Speech does too, in the first line.

## 8. Live: the switch, the refusals and what stays

- The Live broker is the existing path made into a broker: the order service with every refusal, `StrategyPositionManager` for exits and persistence, restart reconciliation, and the dead-man's switch. Nothing is loosened.
- Resting entries (limit, stop) become real orders at the venue. A venue with no support for the type refuses the order, said as a refusal in words ("This venue does not take stop-limit orders. The entry was not placed.").
- Adding to a position needs the per-strategy switch "Allow adding to a position". Off by default. When it is off and the strategy's limit is more than 1, Auto mode is refused up front with a sentence that names the number. Suggestion mode works. The limit is not silently lowered.
- When it is on, an add is still checked by the existing risk limits (maximum order size, maximum position, daily loss and the others). A refused add is announced and the strategy goes on.
- Each add is spoken: "Added to long BTC. Entry 2 of 3, 0.2 at 41,250. Position 0.5, average 41,120."
- `StrategyPositionManager` keeps one record per named entry, plus the shared stop and ladder logic. The persisted file gains a version and reads the old single position as entry "signal".
- Live exits stay market orders sent at bar close (today's behaviour) in step 6. Whether to place resting stops at the venue is a separate decision (open question 8).
- `OnFill` is called when `OrderFilledEvent` arrives for the strategy's order. This closes gap B live. The engine subscribes once and routes by order id.

## 9. What the user hears

Wording is for the Interface channel unless noted. Short sentences. No jargon the user did not choose.

### Fills

- "Bought 0.5 BTC at 41,200. Entry 1, Trend. Stop 40,800. Target 1 at 41,800."
- "Limit order filled. Bought 0.5 at 41,000. The price opened below your limit, so you got the better price." (a gap through the limit)
- "Target 1 hit. Sold half, 0.25 at 41,800. Stop moved to your entry."
- "Stopped out. Sold 0.5 at 40,790. The bar opened below your stop, so the fill is worse than 40,800."
- "Added to long. Entry 2, Pullback, 2 of 3 allowed. Position 0.5, average 41,120."

### Refusals

- "This strategy adds up to 3 entries. Allow adding to a position to run it live."
- "Entry 2 was not placed. Adding would take the position over your maximum."
- "This venue does not take stop-limit orders. The entry was not placed."
- "Not run. 2 problems. The first is Entry 1, exit 2: target 2 is below target 1."

### Check problems (F8 steps through them, each names its place)

- "Condition Pullback: it uses Trend up, which does not exist."
- "Entry 1: no size. Set a default size in Properties."
- "Entry 1, exit 2: target 2 is below target 1."
- "Limit 3: maximum daily loss is zero."
- "Condition Trend up: it uses itself."
- "Pine line 12, column 5: unknown name close2."
- "3 problems. The first is Condition Pullback: it uses Trend up, which does not exist. Press F8 to go to it."

### Results

- First line always names the rules: "Backtest on Terminal rules: stop first, spread, slippage and funding charged."
- "42 trades. Net 3.1 percent. Largest drawdown 6.4 percent. Win rate 48 percent."
- "Entry 3 was skipped 5 times: pyramiding limit 2."
- "Backtest on TradingView rules, 18 trades. Matches the TradingView list: 18 of 18."
- "Does not match the TradingView list. Trade 7 differs: exit price 41,790 against 41,800."

## 10. What changes in the Pine plan

`docs/PINE_SCRIPT_DESIGN.md`, phase 12 ("Strategies"), says a Pine strategy runs through a separate broker emulator that follows TradingView's Strategy Tester rules, "not through StrategyBacktester", and that running Pine strategies on paper or live is not in that stage. This design replaces it.

- A Pine strategy compiles to an `IRunnableStrategy`. Its `strategy.*` calls call the `IStrategyContext` from section 4.
- It runs through the same runner. By default it runs under Terminal rules like any other strategy. Under TradingView rules it is used to compare with TradingView's list.
- Paper and live use the same Simulated and Live brokers. The pyramiding switch (section 8) applies.
- Phase 12 shrinks. The emulator is not built. What is left of it is the `strategy.*` mapping and the TradingView fill model. The phase size (XL) should be re-estimated once steps 3 and 4 are done.
- The edit to `PINE_SCRIPT_DESIGN.md` is made in step 4, when the mapping is built. It is not made here, so this branch changes no doc that another branch is editing.

## 11. How each step is verified

### Step 1: the gap tests (done)

Each test was run unskipped and went red for the stated reason (section 2). Each is now skipped with a reason that names the step that fixes it. A skipped test that is never unskipped is a failure of step 3 or 4, so the unskip is on the step's checklist.

### Step 2: this document

An accessibility review of the builder outline (sentence reading, the short form, Add shapes, F8 problems, the tab and list pattern) before anything is built. The review is of the design. It is not a review of a build.

### Step 3: runner and simulated broker under today's strategies

- Golden trade fixtures under `AccessibleTrader.Tests/StrategyGolden/`. Every existing strategy case must give identical trades through the new runner. Identical means the same entries, exits, prices, quantities, costs and metrics, to the precision the fixtures store.
- Each fixture guard is proven to fail. Change the rounding in `CloseQuantity`, change "stop first" to "target first", drop slippage on exits, skip the carry charge, and drop the entry-bar stop check. Each sabotage must turn a named golden case red. A sabotage that stays green means the fixtures do not cover that rule, and a case is added. Restore with cp and touch, never `git checkout --`.
- The two gap B tests are unskipped here. The two gap A tests are unskipped here too if limit entries are built in this step, otherwise at step 4.
- A change meant to alter trades (gap B changing Kelly sizes, the limit signal) regenerates only the affected cases, with the reason written in the fixture's note and in `docs/CHANGES.md`.
- The causality probe is run through the runner for every script strategy.
- Full suites run on GitHub Actions. Locally only the pieces built.

### Step 4: new orders and features, then Pine

- Each new order kind and each rule in section 7 has a test with a hand-made bar sequence that gives the right fill. Each has a sabotage.
- Property tests: no fill price outside the bar's range except on a gap, no negative quantity, position equals the sum of fills, OCA never leaves two filled.
- Pine `strategy.*` conformance: the list of trades and the strategy's settings come from TradingView for chosen scripts and symbols (since 2026-12-25 Claude reads them from the Strategy Tester's report in a TradingView session Cody logged in to; no CSV export is needed). Those raw exports are NEVER committed, because they come from TradingView. What is committed is the Pine source (ours), our own conclusions and, for each case, a small derived fixture: only our own run's trade list, plus a one-line statement of how it compared. The comparison runs on Cody's machine. Where it differs, the TradingView rules in section 7.2 are corrected and the case is added to the derived fixtures.
- No PineTS, PyneCore or pynescript source is opened or copied.

### Step 5: builder and Strategies window

- Sentence rendering tests (each line reads as its full sentence). Check tests (each problem names its place). Migration round trip tests (section 6.3), with sabotage.
- UI tests against the real window for roving tabs, the list actions, GatedButton reasons, F8 and Shift+F8, and the unsaved-changes question, copied from the Custom indicators pattern.
- Accessibility review of the built window. Spoken wording is checked against section 9.
- Cody hears it. Not marked as heard until he says so.

### Step 6: the live broker

- Needs Cody's go and the trading safety rules. Every existing refusal test must still pass. New tests for the switch, the up-front refusal, the announcements, restart with several entries, and the dead-man's switch.
- First on a practice account (Gemini sandbox, Alpaca paper), as with the earlier live work. Cody tests locally.

## 12. Risks and open questions for Cody

**Decided 2026-12-24: Cody accepted every recommendation below.** Where the text says "open question N" elsewhere in this document, read it as this decision. In particular: limit and stop entries that wait are built in step 3 (item 12), so the Gap A skip text stays "step 3"; a limit fills on touch, with commission only (items 4 and 5); `StrategyProperties` holds a commission kind and a slippage unit from the start (item 7); the list of golden cases that step 3 changes on purpose is shown to Cody before any regeneration (item 2).

Each has a recommendation. They are in rough order of importance.

1. **Same-side signal: backtest reopens, live re-arms.** The two differ today. Recommendation: keep both behind an explicit adapter setting at first, say which one a result used, and aim to move the backtest to the live behaviour later when Cody agrees, since live is what really happens.
2. **Step 3 will change some golden trades on purpose** (gap B changes Kelly sizing, gap A changes any limit signal). Recommendation: do the golden run first, list exactly which cases move, and show Cody the list before regenerating.
3. **Strategies with a limit signal today.** None of the app's own. `ConfigurableStrategy` always sends `LimitPrice: null`, and `OrderType.Limit` appears in Core only in the order services (`GeneralOrderService`, `PaperTradingProvider`, `QuickTradeExecutor`), never in a strategy. So gap A changes no built-in or builder strategy; only C# and script strategies a user wrote with a limit signal. Recommendation: fix it in step 3 as planned, and say so in the release notes for script authors.
4. **Touch versus through for a limit.** Terminal fills when the price just touches the limit. TradingView may need it to go through. Recommendation: Terminal fills on touch, as the simplest rule. Treat the TradingView rule as unknown until a captured list settles it.
5. **Spread on limit fills.** Recommendation: no spread and no slippage on a limit fill, only commission, because a limit fills at its price or better.
6. **Gap B and Kelly sizing.** Making the runner call `OnOrderFilled` makes Kelly-sized strategies size differently, since their real-fill record starts to fill. Recommendation: accept it, since the code was written to work that way, and show the change.
7. **Commission and slippage shapes.** Terminal uses percent. TradingView uses ticks and per-contract commission. Recommendation: `StrategyProperties` holds a commission kind and a slippage unit from the start, to avoid a second change to a public record.
8. **Resting stops at the venue.** Live exits are market orders sent when a bar closes, so a live stop can fill worse than a backtest stop, and a fast move between bar closes is not stopped. Recommendation: a later, separate decision with its own safety review. It is the largest gap between backtest and live after this design, and the results should say so.
9. **The higher-timeframe defect in `ConditionEvaluator`.** Recommendation: leave it until after step 3, then fix it as its own change with a before and after of the Strategy Lab numbers it moves.
10. **Minimum reward-to-risk gate.** Today a plan can skip a setup if the ratio is too low. Recommendation: keep it as a limit sentence in the builder, since removing it changes trades.
11. **Where the plans meet.** `docs/PINE_SCRIPT_DESIGN.md` phase 12 is superseded (section 10). Recommendation: edit it in step 4. The sentence about paper and live not being in phase 12 stops being true.
12. **Skip text for gap A.** The tests say "fixed in step 3". Limit entries that wait are step 4 in Cody's list. Recommendation: build the limit and stop entries of the simulated broker in step 3, since the gap is a defect in the existing backtester and not a new feature. If Cody prefers step 4, the skip text for the two Gap A tests changes to say so.
13. **Several entries need a new live position model.** `StrategyPositionManager` holds one position. Recommendation: step 6 gives it named entries. Until then Live refuses any strategy with a pyramiding limit above 1, in line with section 8.
14. **Migration of Score and Sequence.** Settled: section 14.4 gives the shapes, checked against the evaluator (6.1 rule 5). Two choices remain, in 14.9 items 8 and 9.
15. **Pine plan size.** Phase 12 (XL) may shrink a lot. Recommendation: re-estimate after step 3.
16. **Alerts and the builder's limits.** "Wait after a loss" and "max trades a day" are new live logic and need their own announcements. Recommendation: build them as strategy-level gates in the runner so backtest and live share them.

## 13. Inconsistencies found while writing this

- `docs/PINE_SCRIPT_DESIGN.md` says Pine strategies run through a separate emulator and not in paper or live. The decision of 2026-12-22 contradicts it (section 10).
- The backtester and the live engine disagree on a same-side signal (section 5).
- The live exit is a market order at bar close. The backtest fills at the level (section 3).
- `BaseStrategy` keeps a real-fill record that nothing feeds (gap B).
- `EntryTrigger` kinds other than Immediate are stored and shown in the editor but not applied (section 3).
- The `docs/CUSTOM_INDICATORS_WINDOW.md` layout this design copies is on branch `att-pine-text` and is not yet in this branch's tree. The window layout in section 1.3 is a description of it, and should be checked against it when the branches meet.
- The golden fixtures directory `AccessibleTrader.Tests/StrategyGolden/` does not exist yet in this branch.

## 14. Builder outline: decided

From the accessibility review of the builder design, 2026-12-22. This is a design, not a build; step 5 builds it and is reviewed again then. Wording in section 9 and the examples above already follow it.

### 14.1 The widget

1. Five sections, Properties, Conditions, Entries, Exits, Limits. Each is a heading with its count ("Conditions (3)") and one listbox with the same name. Not a tree (it would bring back nesting), not a treegrid (cells for one-sentence lines), not a list of buttons (no selection, no "2 of 5"). In browse mode H and Shift+H jump between sections and every line reads as text.
2. Real roving focus on the options (tabindex), not aria-activedescendant, because Orca follows real focus better. Each option also opens on a click, since Enter in browse mode sends a click.
3. Two Tab stops per section: the listbox, then a toolbar named "Conditions actions" (Add condition, Edit, Move up, Move down, Delete) with arrows moving between its buttons. Buttons that cannot act stay focusable and say why ("Choose a condition first."). An empty section shows "No conditions yet. Choose Add condition." and the Add button. Properties is a fixed list with no toolbar.
4. Keys in a listbox: Up, Down, Home, End, first-letter type-ahead; Enter edits; Delete asks inline; Alt+Up and Alt+Down move the line ("Moved to 2 of 5."); Page Up and Page Down go to the previous or next section. F2 is not used, since F2 is the chart and narration mute.
5. One Exits listbox, in entry order. Every exit line starts with its entry: "Entry 1, exit 2: ...".
6. The panel's first paragraph is a summary, not a live region: "Trend Pullback. 3 conditions, 2 entries, 3 exits, 2 limits. Not checked." A "Read outline" button reads every line through the app's speech; Escape stops it.

### 14.2 The sentence on each line

7. The accessible name is the whole visible sentence, starting with the place label that Check also uses: "Entry 1: when Long setup, go long, 1 percent of equity, market, at the next bar's open." A line with a problem starts "Problem." in both its name and its visible text. Nothing is shown by colour or icon alone.
8. Lists inside a sentence: up to 4 members said in full; past that, the first three and "and N more", as elsewhere in the app. Equal target rungs collapse: "4 targets of 25 percent each, at 1, 2, 3 and 4 R". Unequal ones: "4 targets: 1 R for 40 percent, 2 R for 30 percent, and 2 more".
9. Space on a line speaks the full detail through the app's speech: every member, every rung, who uses this condition, any migration note. Long detail is not put in aria-describedby, which screen readers read unevenly on options.
10. Arrowing through a listbox is read by the screen reader only; the app stays silent there, as in the Custom indicators window.

### 14.3 Editing a line (the short form)

11. Inline, not a dialog. A group named "Edit Entry 1" or "New condition" takes the place of that section's listbox and toolbar while it is open; the other sections stay.
12. Focus goes to the first field (a condition's name first). Buttons Apply and Cancel. Enter in a one-line field applies; Escape cancels. Afterwards focus returns to the line, or to the Add button when a new item was cancelled (a cancelled new item is not created). Apply says "Applied." and the sentence; Cancel says "Cancelled."
13. The blanks become ordinary labelled controls named by meaning: "Side", "Order type", "Fills at", "Size", "Condition". The form starts with a plain paragraph "Sentence: ...". A field that depends on another (Limit price after Order type) comes straight after it, so Tab follows the sentence. A bad number is marked invalid with its message; Apply goes to that field and says the message. Apply does not run Check: an unfinished item can be applied and Check lists it later.
14. Hearing the sentence change: after a field's change event, and 700 ms with no further change, the whole sentence is said once: "Now: ...". The "Sentence:" paragraph updates too.

### 14.4 Condition kinds, all flat

15. A condition's form has a "Kind" choice: all of; any of; none of; not all of; at least N points among; more than 0 points among (only from migration); in this order. Below it, members, each a group named "Member 2 of 4" with: kind of member (Signal or Condition), which one, and Points (point kinds) or Bars (in this order). Add member puts focus on the new member and says "Member 3 added." In this order has Earlier and Later on each member.
16. Sentences:
    - "Long setup: all of Trend up, Pullback."
    - "Breakout: any of Close above upper band, Volume spike."
    - "Calm: none of Gap up, Gap down." (true when every one is false)
    - "Calm: not all of A, B." (true unless every one is true)
    - "Setup: at least 3 points among: A (2 points), B (1 point), C (1 point)."
    - "Setup: in this order: A at most 5 bars before B, B at most 3 bars before C, C within the last 2 bars." (this is what the evaluator does; see 6.1 rule 5)
17. Check for kinds: a points threshold above the most possible ("Condition Setup: needs 3 points but the most possible is 2."), an in-this-order condition with fewer than 2 steps, a member with nothing chosen.

### 14.5 Using one condition in another

18. A member or an entry's "when" is picked from a plain select labelled "Condition" (not an ARIA combobox). It lists only names that can be used: not the condition itself, and not one that already uses it ("Conditions that use this one are not listed."). Check still reports a condition that uses itself or goes round in a circle, since those can arrive by migration or import.
19. A name that no longer exists shows in the sentence as "Trend up, missing" and in Check as "Condition Pullback: it uses Trend up, which does not exist."
20. Names are unique ignoring case, at most 40 characters, with no comma, colon or semicolon (the sentences use them). Rename updates every use without asking and says "Renamed Trend up to Uptrend. Updated 2 conditions and 1 entry."
21. Delete asks inline, a group named by its question. Used: "Delete condition Trend up? It is used by Pullback, Long setup and Entry 1. They keep the name, marked missing, and Check will list them. This cannot be undone." Not used: "Delete condition Trend up? This cannot be undone." Buttons Delete and Cancel, focus on Cancel, Escape cancels. Afterwards focus goes to the next line (else the previous, else Add) and it says "Deleted Trend up. 2 conditions." A condition's form shows "Used by: ...".

### 14.6 Adding from a shape

22. Add opens an inline group "Add condition" with a radio group "Shape" (one Tab stop, arrows move). Each label is the shape and one line of help ("Any of. True when at least one holds."). Continue (or Enter on a radio) opens the form with that kind chosen, which can still be changed; Escape cancels. When only one shape exists the step is skipped. Add exit asks "For which entry", preset when there is one entry.

### 14.7 Check and F8

23. Check marks the problem lines. Each problem has its item, maybe a field, and a message starting with the place. Said through the app's speech, shown in a paragraph that is not a live region: "3 problems. The first is Condition Pullback: it uses Trend up, which does not exist. Press F8 to go to it."
24. F8 and Shift+F8 work anywhere in the Builder tab and move to the line with the problem, or to the field when its form is open. A problem with no line ("No entries") goes to that section's heading or its Add button. It says "Problem 2 of 3. Target 2 is below target 1." At the ends: "Last problem. 3 of 3." with no wrap. With none: "No problems. Press Check." Applying an edit clears only that item's problem. The results are also a listbox "Problems (3)" where Enter does what F8 does.

### 14.8 Taken from the Custom indicators window

25. Roving tabs, the status paragraph that is not a live region, and the unsaved-changes question. The Builder is unsaved when the strategy differs from what was last opened or saved. Open, New, Import, Run on chart and closing ask inline first ("{Name} has unsaved changes. Save them before ...?" Save and continue, Discard changes, Cancel; focus on Save and continue). Opening a strategy puts focus on the first section's listbox.

### 14.9 Open items for Cody

**Decided 2026-12-24: Cody accepted every recommendation below.** For the items with two choices: 3 = offer both "none of" and "not all of"; 4 = Page Up and Page Down, to be tried with a screen reader in the real window; 5 = Undo with Ctrl+Z; 6 = four members in full, then "and N more"; 7 = 700 ms; 8 = keep the evaluator's backward counting; 9 = new strategies score a condition member only when it is true, migrated ones keep the old rule.

1. An entry's "when" names exactly one condition (recommended), so joining two needs a named "all of" condition. The other choice, "when A and B" inline, brings nesting back.
2. Entries have a number and an optional name, both always said ("Entry 1, Trend"). Recommended.
3. Offer both "none of" and "not all of" (recommended), or one.
4. Page Up and Page Down to jump sections, beside Tab. Must be tried with a screen reader in the real window, since it may take those keys.
5. Undo (Ctrl+Z) for the last Apply or Delete. A builder has more to lose than one source field.
6. Four members said in full before "and N more", or longer lists in full.
7. 700 ms before the changed sentence is said, or shorter.
8. In this order: keep the evaluator's backward counting (each step "at most N bars before the next"), as written above, or change to "within N bars after the step before" for new strategies (that would change trades for migrated ones, so they would keep the old rule).
9. Points from a nested condition: migrated strategies keep the old rule (points of its true signals even when it is false). For new strategies, recommended: a condition member scores its points only when it is true.

### 14.10 Decided while building (piece 2)

Piece 2 adds the limits, the order types, the new exits, percent-of-equity size, several entries and the pyramiding and fill rules to the outline, with sentences and checks for each, and `OutlineStrategy`, which runs an outline as orders. An outline migrated from each golden spec (all 18 spec cases) gives identical trades through `OutlineStrategy` and through the old signal path. Every choice below was made by the builder because nothing earlier fixed it. Each is marked "Decided by the builder, not yet by Cody" and is Cody's to change.

1. **The price rule of a limit, stop or stop limit order.** The offset is measured from the signal bar's close, in percent of the close or in times the bar ATR at the signal bar. A buy limit sits below the close, a buy stop above, a sell is the mirror. A stop limit's stop sits at its offset and its limit sits beyond the stop by the limit offset (buy higher, sell lower), measured from the close. Decided by the builder, not yet by Cody.
2. **The stop and the targets keep the prices the plan worked out at the signal close**, even when the entry is a limit or stop order that fills at another price. Decided by the builder, not yet by Cody.
3. **A waiting limit or stop order is not cancelled when its condition turns false.** It lives until it fills, its "cancel after N bars" runs out (the order is cancelled on the bar after it has waited N bars), or the same entry signals again and replaces it. Decided by the builder, not yet by Cody.
4. **Percent of equity** sizes from the signal bar and wins over the entry's own size. Under the terminal fill rules it is a position worth that percent of the realised equity at the signal, at the order's expected price (the close for a market order, the limit or stop price otherwise), which is what the Pine path does under those rules. Under the TradingView fill rules it uses the Pine path's rule itself (7.2 item 15, one shared function, `TradingViewSizing`): the realised equity plus the open profit of every open entry marked at the signal close, times the percent, less a cash-per-order commission, divided by the signal close on the tick (a resting limit or stop order uses its own price for both the marking and the division, as the broker does at a limit fill), then rounded down to six decimals. The outline has no tick size or commission setting, so on the tick and the commission the shared function sees none yet. One difference remains: the Pine path's broker sizes when the order fills, so a stop that closes a position on the fill bar before the entry fills changes its equity; `OutlineStrategy` sizes when it gives the order, so it does not see that. An entry with a percent of equity and no other size is run with a nominal size of 1 for the old path's sake, and the old spec refuses it. Decided by the builder, not yet by Cody.
5. **Limits are enforced by not entering**, and each refusal is counted and said in the run's notes ("Entry 1 was skipped 5 times: outside the trading hours."). A limit never closes anything. Decided by the builder, not yet by Cody.
6. **Trading hours** are read on the signal bar's own start time of day on the market's clock (item 18), start included and end excluded. An end earlier than the start means the window runs past midnight, so overnight hours are allowed, not a problem. Decided by the builder, not yet by Cody.
7. **Maximum daily loss** compares realised equity with the equity at the first bar of the calendar day on the market's clock (item 18). It stops entries for the rest of that day when the loss is at least the limit. **Maximum drawdown halt** compares realised equity with its best so far and stops entries for good, saying so once. Both use realised equity, so an open trade's loss does not count until it closes. Decided by the builder, not yet by Cody. **Replaced by 14.11 item 2.**
8. **Wait N bars after a loss** means N whole bars pass after the bar the losing trade closed on, before an entry can fill. With the next bar's open fills, a signal on the loss bar plus N fills on the loss bar plus N plus 1. With bar-close fills (FillOnBarClose) an order fills on its own signal bar, so the signal must come one bar later, on the loss bar plus N plus 1, to fill on that same bar. Checked on the golden BTC 15 minute data (loss on bar 28, wait 3): next open, a signal on bar 30 is refused and one on bar 31 fills on bar 32; bar close, a signal on bar 31 is refused and one on bar 32 fills on bar 32. Before this check bar-close fills were one bar early (the signal on bar 31 filled on bar 31). Nothing in the code or docs defined it otherwise; the step 4 runner's own gate counts signal bars the same way for both modes and was not changed. A refused signal is not retried while its condition stays true; the setup waits for the condition to turn false and true again, as before. The outline has no FillOnBarClose setting yet (an internal switch on `OutlineStrategy` carries it), so the bar-close rule is for when it gets one. **Max trades a day** counts entry fills on the fill's calendar day on the market's clock (item 18). Decided by the builder, not yet by Cody.
9. **Minimum reward to risk** stays where it was, as the plan's own gate, and is counted in the notes when it refuses a setup.
10. **Several entries** have their own ids ("1", "2"), their own setup state and their own exit ids ("1-stop", "1-tp1"). An entry on the opposite side of a held position follows the run's "reverse on signal" setting (`AllowReverseOnSignal`, on by default; Cody, 14.11 item 4). On: the broker's own reversal closes the position ("Reversed by entry 2") and opens the new one. Off: the entry is skipped with a note ("a trade on the other side is open and reversing on a signal is off"). The "reverse on opposite" exit kind is gone. Decided by the builder, not yet by Cody.
11. **Same entry signals while its own trade is open** follows the run's settings, as the old path did: dropped when reversing is off, only the exits re-set for "re-arm only", close and reopen otherwise. The backtester gives `OutlineStrategy` those two settings before the run (`IOutlineRunHost`) and adds its notes to the result. Decided by the builder, not yet by Cody.
12. **Exit after N bars** closes an entry once the bar number minus its entry bar is at least N. **Exit on a condition** evaluates the named condition on each bar for each open entry and closes it when true. Both close the whole entry. Decided by the builder, not yet by Cody.
13. **The own ATR trail** (a trail exit with its own multiple and period) replaces the stop's ATR numbers; without them the trail uses the stop's, as a migrated strategy always did. Decided by the builder, not yet by Cody.
14. **Pyramiding and fill rules** are properties of the outline and ride unchanged into the run's properties. A pyramiding limit below 1 is a problem. A skipped entry is said by the broker ("Entry 1 was skipped: pyramiding limit 1."). Decided by the builder, not yet by Cody.
15. **The old saved spec cannot hold** any of the new items. `ToSpec` refuses an outline that uses a limit other than minimum reward to risk, a non-market order, a percent of equity, a cancel time, pyramiding other than 1, non-default fill rules, an entry with no stop, or an exit after bars, on a condition or an own ATR trail. It says which. Decided by the builder, not yet by Cody.
16. **An entry with no stop runs** (Cody, 14.11 item 3). Check says "Entry 1: no way out. Add a stop, a target, a trail or an exit." when it has none of a stop, a target, a trail, an exit on a condition or an exit after bars, and "Entry 1: sized by risk but has no stop." when a risk size has nothing to measure from. `RiskPlanResolver.ResolveOpen` works out the plan without inventing a stop: no stop order is placed, risk multiples cannot be measured, and the minimum reward to risk does not apply to an entry with no stop or no target. Where the spec was silent, Decided by the builder, not yet by Cody: a target in risk multiples, a breakeven and an ATR trail on an entry with no stop are each a Check problem; a trail counts as a way out but a breakeven alone does not; a stop-only entry with no targets now runs through the outline (the old path never ran it).
17. **The engine half of step 5 (2026-12-25), what now holds.** Decided by the builder, not yet by Cody. (a) `OutlineStrategy` warms higher time frames the way `ConfigurableStrategy` does (the same prewarm calls, no signal until warm on a live chart, one sentence while it waits). (b) It publishes `SetupArmedEvent`, `SetupConfirmedEvent`, `SetupEntryReachedEvent`, `SetupReconfirmedEvent` and `SetupDroppedEvent` with the old type, bar and payload, and nothing while backtesting. (c) It says the retired-signal and retired-risk sentences once, the "bars loaded. Signals begin once warm." sentence, the higher-timeframe sentence, the setup-skipped alert and the auto-promotion alert, in the old words on the old channels. A several-entry outline names its events "Name, Entry N" and its instance "id:N". (d) Pure-pulse suppression of dropouts and the auto-promotion to Immediate are per entry (the old path had one switch for the whole tree). (e) Live, `ITradingStrategy.OnBar` runs the same per-bar work against a recording context that holds no position and turns the first entry, with its stop and rungs, into a `StrategySignal`; market and limit entries are given, stop and stop-limit entries are refused with one sentence. (f) Limits that need the account's fills (daily loss, drawdown, wait after a loss, trades a day) are not applied to a live suggestion, and it says so once in plain words; trading hours and minimum reward to risk are. (g) The resolver gets the account's equity only when not backtesting (the old path also gave it in an app backtest, a deliberate difference). (h) `ConfigurableStrategyFactory` is the single place that chooses: a strategy runs as its outline only when the library holds that outline, it is migrated, has no script, and the spec given is exactly the outline's own spec view. An edited copy, a Strategy Lab variant, a script and a not-migrated outline run as the spec. A not-migrated outline is in the library's spec view again (from its kept old spec) so it keeps running. The registry, auto-loader, library facade, workspace restore and strategy modal all go through the factory. (i) Strategy Lab builds its own factory with no outline library, so Lab runs specs. (j) An outline the old spec cannot hold (several entries and so on) is not in the spec view, so the registry and auto-loader cannot reach it yet; the Strategies window and step 6 bring it. Live order placement stays on today's engine (step 6).
18. **The clock** (Cody, 14.11 item 1) is the market's own, `MarketEventChartZone.For(MarketType)`: US Eastern for stock, index, options, futures and bonds, UTC otherwise and when no market is known. `OutlineStrategy` takes the market from the run's chart (`WorkspaceState.SelectedMarketType`), or a host can name a clock with `UseClock`. Daylight saving is handled by `TimeZoneInfo.ConvertTimeFromUtc`. Trading hours, the day of the daily-loss limit and the day of trades a day all use it, and overnight windows still work. The hours sentence names it: "between 09:30 and 16:00 New York time", "UTC", or "market time" when the sentence is said without a run's market. Where the spec was silent: it reads the chart's market, not a per-symbol market, and the outline does not record the clock. Decided by the builder, not yet by Cody.

### 14.11 Cody's answers, 2026-12-25

Cody accepted every recommendation and asked for all of step 5 to ship in 2.19 (the save format and the Strategies window included, so 2.19 waits for them).

1. **The clock.** Trading hours and the daily-loss day use the market's own clock, `MarketEventChartZone.For`: New York for stock, index, options, futures and bond markets; UTC for crypto and forex. The sentence names it ("between 9:30 and 16:00 New York time"). Replaces 14.10 items 6 and 7 on the clock.
2. **Daily loss and drawdown** close everything when the limit is reached, as TradingView's `strategy.risk.max_intraday_loss` and `strategy.risk.max_drawdown` do. The exact TradingView rule was checked against real TradingView runs and is built in the broker (7.2 items 21 to 23). The runs showed one difference from what Cody was asked: the daily loss counts the open trade's loss, but TradingView's drawdown counts **closed equity only** (the peak and the fall are both after closing fills), so ours does the same. The outline gives both limits to the broker on every bar as percent of equity, and the daily loss carries the run's clock (item 1) on `RiskLimit.DayZone`, so a stock run's day turns at New York midnight; a Pine script's limit carries its symbol zone the same way. The old outline-side check on realised equity is gone. Replaces 14.10 items 5 (for these two limits) and 7.
3. **An entry with no stop runs.** Check requires some way out (a stop, a target, a trail, an exit on a condition or after N bars), and an entry sized by risk needs a stop. Replaces 14.10 item 16.
4. **The opposite side's signal** follows the run's "reverse on signal" setting (`AllowReverseOnSignal`, on by default), as today's builder does. The per-entry "reverse on opposite" exit kind is removed. Replaces 14.10 item 10.
5. **Saving in the new form and the Strategies window** ship in 2.19.

Kept as decided by the builder (not asked): plan prices stay on limit fills (14.10 item 2), waiting orders are not cancelled when the condition turns false (item 3), and trades a day counts entries (item 8).

### 14.12 Decided by the builder, not yet by Cody (Strategies window, stages A to C, 2026-12-25)

Built: the window frame, the ported tabs, the outline editor (stage B) and bundle format 2 (stage C). Items 10 to 20 are stage B and C decisions.

1. **Nothing in the old Strategy manager is dropped.** The tabs are Builder, Pine Script, C#, Running (the old Active list: Pause, Resume, Remove) and Strategy Lab. The old Backtest tab is now the Backtest settings and Results groups at the bottom of the Builder tab; the Lab keeps using the same settings. Results is an `h3` of plain paragraphs, with the trade log in a details element, and no live region.
2. **A not-migrated strategy is a normal option in the Saved strategies list**, named "{Name}, not migrated". Choosing it shows a sentence with the reason from the migrator's note. It can still be started and backtested through its old spec, so nothing is lost or hidden.
3. **A strategy that places orders by itself (Auto) takes two presses to start.** The first press asks "{Name} places real orders on your account by itself while it is on. Start it?" with focus on Cancel. The question is spoken on the Error type, interface channel. Starting a Suggestion strategy needs no question.
4. **Delete asks inline** with focus on Cancel, and Escape cancels the question before it closes the window.
5. **Start, Delete and Run backtest work by spec id, and by outline id when there is no spec view.** A saved outline the old spec cannot hold (for example two entries) now starts, stops and backtests through the coordinator's outline path (`CreateFromOutline`). Its warm-up is the default floor, because the analyzer only reads a spec. Starting it arms the outline's own auto-start flag; Stop and removing it disarm. The auto-loader loads armed outline-only strategies after the spec loop and skips any outline that still has a spec view, so nothing loads twice. Only an outline the factory refuses (no entries, a script, or not moved into the outline) gets "This strategy cannot be run. It has no entries or it is a script."
6. **The Pine Script tab only checks** a strategy (it calls `PineStrategy.Create` and lists the problems). It cannot save or run one yet, and says so. There is no Pine strategy library to list. *Superseded 2026-12-26:* the tab now has a saved list (`PineStrategyLibrary`, kept in `pine-scripts.json` beside the scripts and libraries), New, Save, Delete, a fill-rules choice and Run backtest (`PineStrategyBacktest`, the Strategy Lab's `pine-strategy` loop over the chart's bars, with the tick estimated from the prices). Accessibility lead decisions: focus stays on Run backtest (aria-disabled while running); the Pine questions have their own ids; duplicate titles get " (2)"; spoken names are cut at 60 characters; status paragraphs speak once and repeat when said again; the Builder's capital field says what it is for and its drawdown label says open trades count. Running a Pine strategy live (paper or broker) is not built.
7. **Results are spoken, not live.** Every status sentence (backtest, Lab, import, Start/Stop, C# compile, Pine check) is a plain paragraph and is also sent once through `FeedbackRequestEvent` on the interface channel, after the render that shows it.
8. **The C# tab is the old Custom Script panel** (only where the host allows custom scripts, which Hosted does not), not the indicator panel, because a strategy is compiled differently from an indicator.
9. **The window's modal name is "Strategies"** (was "Strategy manager"); the heading id is `strategies-title`.
10. **The delete question mentions Undo** ("Control Z takes it back") and names who uses a condition ("It is used by Entry 1").
11. **Add opens the form with the new line already in the outline.** Cancel (button or Escape) takes the line back out and says "Cancelled. Nothing was added."
12. **Editing a member from a condition form** works on a copy: Apply or Cancel returns to the condition form, and the condition's other unsaved fields typed before opening the member are kept as typed (the form stashes them and puts them back; nothing is applied until Apply on the condition form). Fixed 2026-12-25 after the accessibility review found they were silently reset. Focus returns to the member just worked on, or to Add signal when there are none.
13. **Import is not guarded by the unsaved question** (it only adds, never replaces).
14. **Read outline** speaks one line per step, paced by length (55 ms a character, 0.7 to 7 seconds), stoppable with Escape; it does not move focus.
15. **Properties is one form**, not a list of lines; the Properties list has a single line, "Properties".
16. **Add exit** goes on the entry you choose in the form (first entry by default) and is refused with a reason when there are no entries.
17. **No "Now:" speech while arrowing in a list**; the line's sentence is the speech. Only moves say where the line is now.
18. **Undo depth is 20**; dirty is judged by comparing the saved JSON, so changing something and changing it back is not dirty.
19. **Ctrl+Z and Alt+Up/Down are owned by the outline** inside `data-owns-keys="outline"`; keyboard.js leaves them alone there. F8 was never trapped.
20. **Bundle format 2** holds an `Outlines` list beside `Strategies`. A bundle with no outlines is still written as format 1. Import follows the same rules as specs (never overwrite, never auto-start, no program code); an outline whose id matches a saved spec or outline is skipped.
21. **Ctrl+Z inside an open form or over the delete question is the field's own undo** (2026-12-25). The outline's undo runs only when no form is open and no delete question is showing. Undo says what it reverted: "Undone. Entry 1 is back.", "Undone. Entry 1 is gone.", "Undone. Move reverted." or "Undone. {line} reverted."
22. **Export** (2026-12-25): a Builder fieldset before Import. "Export selected strategy" and "Export all strategies" write a version 2 bundle (specs and outlines, source "Accessible Trade Terminal") into a read-only box, then offer Copy to clipboard and Save as file (`strategy-<name>.json`, `strategies-<yyyy-MM-dd>.json`). The file holds the saved version; with unsaved edits open the usual unsaved question comes first. Decided by the builder.
23. **A choice that adds or removes form fields says so** ("Now 1 more field: Points needed."). Not done: marking one invalid field with aria-invalid, because the form validators return one message for the whole form and do not name a field.
24. **The Builder tab order is** saved list, actions (Start, Delete, Run backtest), any open question, New strategy, then the editor. Progress lines in the Lab are shown but only the first and last are spoken. The delete question for a strategy is spoken, and a repeated identical result is spoken again.
