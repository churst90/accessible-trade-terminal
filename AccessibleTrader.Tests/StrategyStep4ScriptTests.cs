using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Scripting;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using static AccessibleTrader.Tests.StrategyStep4Tests;

namespace AccessibleTrader.Tests;

/// <summary>
/// Step 4, item 8: a C# script class that implements IRunnableStrategy compiles, and the backtest
/// runs it through the strategy runner as it is (no signal adapter in front of it).
/// </summary>
[Collection("ScriptWorker")] // compiles with Roslyn and flips an environment variable
public class StrategyStep4ScriptTests
{
    private const string Script = """
        using System;
        using System.Collections.Generic;
        using AccessibleTrader.Sdk.Models;
        using AccessibleTrader.Sdk.Plugins;
        using AccessibleTrader.Sdk.Strategies;

        namespace UserStrategies {
        public sealed class TwoEntries : IRunnableStrategy
        {
            public StrategyProperties Properties => new StrategyProperties(PyramidingLimit: 2);

            public void OnBar(IStrategyContext context, StrategyMarket market)
            {
                if (market.Index == 2)
                {
                    context.Entry(new EntryOrder("A", OrderSide.Buy, 1, null, null));
                    context.Exit(new ExitOrder("tp", "A", 103, null, null));
                }
                if (market.Index == 3)
                    context.Entry(new EntryOrder("B", OrderSide.Buy, 1, null, null));
            }

            public void OnFill(IStrategyContext context, FillInfo fill) { }
        }
        }
        """;

    private static RoslynScriptingService NewScripting() =>
        new(workerLauncher: new DefaultProcessLauncher(), workerPathResolver: ScriptWorkerPath.Resolve);

    private static async Task<T> InProcess<T>(Func<Task<T>> body)
    {
        const string name = "ACCESSIBLETRADER_SCRIPT_IN_PROCESS";
        var before = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, "1");
        try { return await body(); }
        finally { Environment.SetEnvironmentVariable(name, before); }
    }

    // The in-process switch is honoured only in DEBUG builds (CI runs Release), so the compile half
    // is split by configuration, as in OutOfProcessScriptingTests: Debug compiles the script in
    // process and runs it; Release must refuse it with the sandboxed worker's reason.
    [Fact]
    public async Task A_script_that_places_its_own_orders_compiles_in_process_in_Debug_only()
    {
        var result = await InProcess(async () => await NewScripting().CompileStrategyAsync(Script));
#if DEBUG
        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.IsType<RunnableScriptStrategy>(result.Strategy);
        AssertTwoTrades(await Backtest(result.Strategy!));
#else
        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("IRunnableStrategy") && e.Contains("sandboxed worker"));
#endif
    }

    // The runner half, in every configuration: the wrapper a compiled script gets is handed to the
    // runner as it is (no signal adapter), so its own orders are the trades.
    [Fact]
    public async Task The_backtest_runs_a_wrapped_order_placing_strategy_through_the_runner()
    {
        AssertTwoTrades(await Backtest(new RunnableScriptStrategy(new TwoEntries())));
    }

    // Flat bars; bar 5 reaches 103.5. A fills at bar 3's open (100) and its target 103 fills on bar 5.
    // B (given on bar 3) fills at bar 4's open (100), the limit of 2 allows it, and runs to the end
    // of the data at 100. Two trades: A +3, B 0.
    private static Task<BacktestResult> Backtest(ITradingStrategy strategy)
    {
        var bars = Flat(12);
        Set(bars, 5, 100, 103.5, 99, 103);
        return new StrategyBacktester().RunAsync(strategy, bars,
            new BacktestConfig(WarmupBars: 0, ReplayProfiles: false, CommissionRate: 0, SlippagePercent: 0, SpreadPercent: 0));
    }

    private static void AssertTwoTrades(BacktestResult run)
    {
        Assert.Equal(2, run.Trades.Count);
        Assert.Equal(new[] { 103.0, 100.0 }, run.Trades.Select(t => t.ExitPrice!.Value).ToArray());
        Assert.Equal(3.0, run.Trades.Sum(t => t.PnL!.Value), 9);
    }

    // The script above, as plain C#.
    private sealed class TwoEntries : IRunnableStrategy
    {
        public StrategyProperties Properties => new StrategyProperties(PyramidingLimit: 2);

        public void OnBar(IStrategyContext context, StrategyMarket market)
        {
            if (market.Index == 2)
            {
                context.Entry(new EntryOrder("A", OrderSide.Buy, 1, null, null));
                context.Exit(new ExitOrder("tp", "A", 103, null, null));
            }
            if (market.Index == 3)
                context.Entry(new EntryOrder("B", OrderSide.Buy, 1, null, null));
        }

        public void OnFill(IStrategyContext context, FillInfo fill) { }
    }

    // The default (sandboxed) path cannot carry orders yet, and says why rather than "no class found".
    [Fact]
    public async Task The_sandboxed_worker_path_refuses_such_a_script_with_a_reason()
    {
        var result = await NewScripting().CompileStrategyAsync(Script);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("IRunnableStrategy") && e.Contains("sandboxed worker"));
    }
}
