using System.Reflection;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.PineScript.Host;

public sealed class PineStrategy : IRunnableStrategy
{
    public sealed record CreationResult(
        PineStrategy? Strategy,
        IReadOnlyList<string> Problems,
        StrategyProperties? Properties = null);

    private static readonly HashSet<string> SupportedStrategyNames = new(StringComparer.Ordinal)
    {
        "strategy",
        "strategy.entry", "strategy.exit", "strategy.close", "strategy.close_all",
        "strategy.cancel", "strategy.cancel_all",
        "strategy.risk.max_intraday_loss", "strategy.risk.max_drawdown",
        "strategy.opentrades.entry_id", "strategy.opentrades.entry_price",
        "strategy.opentrades.entry_time", "strategy.opentrades.entry_bar_index",
        "strategy.opentrades.entry_comment", "strategy.opentrades.profit",
        "strategy.opentrades.size", "strategy.opentrades.commission",
        "strategy.closedtrades.entry_id", "strategy.closedtrades.entry_price",
        "strategy.closedtrades.entry_time", "strategy.closedtrades.entry_bar_index",
        "strategy.closedtrades.entry_comment", "strategy.closedtrades.exit_id",
        "strategy.closedtrades.exit_price", "strategy.closedtrades.exit_time",
        "strategy.closedtrades.exit_bar_index", "strategy.closedtrades.exit_comment",
        "strategy.closedtrades.profit", "strategy.closedtrades.size",
        "strategy.closedtrades.commission",
        "strategy.opentrades.profit_percent", "strategy.opentrades.max_runup",
        "strategy.opentrades.max_runup_percent", "strategy.opentrades.max_drawdown",
        "strategy.opentrades.max_drawdown_percent", "strategy.opentrades.capital_held",
        "strategy.closedtrades.profit_percent", "strategy.closedtrades.max_runup",
        "strategy.closedtrades.max_runup_percent", "strategy.closedtrades.max_drawdown",
        "strategy.closedtrades.max_drawdown_percent", "strategy.closedtrades.first_index",
        "strategy.default_entry_qty",
        "strategy.netprofit_percent", "strategy.grossprofit_percent", "strategy.grossloss_percent",
        "strategy.openprofit_percent", "strategy.avg_trade", "strategy.avg_trade_percent",
        "strategy.avg_winning_trade", "strategy.avg_winning_trade_percent",
        "strategy.avg_losing_trade", "strategy.avg_losing_trade_percent",
        "strategy.max_drawdown_percent", "strategy.max_runup_percent",
        "strategy.max_contracts_held_all", "strategy.max_contracts_held_long", "strategy.max_contracts_held_short",
        "strategy.account_currency", "strategy.margin_liquidation_price",
        "strategy.position_size", "strategy.position_avg_price", "strategy.position_entry_name",
        "strategy.equity", "strategy.netprofit", "strategy.openprofit",
        "strategy.initial_capital", "strategy.opentrades", "strategy.closedtrades",
        "strategy.wintrades", "strategy.losstrades", "strategy.eventrades",
        "strategy.grossprofit", "strategy.grossloss",
        "strategy.max_drawdown", "strategy.max_runup",
        "strategy.long", "strategy.short", "strategy.direction.long",
        "strategy.direction.short", "strategy.direction.all",
        "strategy.fixed", "strategy.cash", "strategy.percent_of_equity",
        "strategy.commission.percent", "strategy.commission.cash_per_contract",
        "strategy.commission.cash_per_order",
        "strategy.oca.none", "strategy.oca.cancel", "strategy.oca.reduce",
    };

    private readonly PineRunner _runner;
    private readonly List<string> _notes = new();
    private bool _errorRecorded;

    private PineStrategy(PineRunner runner, StrategyProperties properties, TimeZoneInfo dayZone)
    {
        _runner = runner;
        Properties = properties;
        DayZone = dayZone;
    }

    /// <summary>
    /// The zone a daily loss limit counts its days in: the symbol's time zone, as TradingView does (UTC when
    /// none is known). The caller gives it to the broker it runs the strategy on.
    /// </summary>
    public TimeZoneInfo DayZone { get; }

    public StrategyProperties Properties { get; }
    public IReadOnlyList<string> Notes => _notes;
    // What the script plotted, one value per bar run so far.
    public IReadOnlyList<PinePlotSeries> Plots => _runner.Plots;

    public static CreationResult Create(
        string source, PineRuntimeOptions? options = null, FillRules fillRules = FillRules.Terminal,
        IPineLibrarySource? libraries = null)
    {
        options ??= new PineRuntimeOptions();
        // A strategy runs every bar as a closing bar, which the runtime times as a live update (100 ms by
        // default, for a chart's ticks). A backtest is not live: a pause of the machine on one bar (a
        // collection, another busy task) stopped it part way, so its trades depended on the load. Each bar
        // gets the history run's limit instead (5 seconds by default); a loop is still stopped by the step
        // limit, which counts steps, not time.
        options = options with { UpdateTimeBudget = options.HistoryTimeBudget };
        var problems = new List<string>();
        var tree = PineParser.Parse(source ?? string.Empty);
        if (tree.Diagnostics.Count > 0)
        {
            foreach (var d in tree.Diagnostics)
                problems.Add($"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}");
            return new CreationResult(null, problems);
        }

        var bound = PineBinder.Bind(tree, libraries);
        if (bound.Diagnostics.Count > 0)
        {
            foreach (var d in bound.Diagnostics)
                problems.Add($"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}");
            return new CreationResult(null, problems);
        }
        if (bound.Kind != PineScriptKind.Strategy)
        {
            problems.Add("The script is not a strategy script.");
            return new CreationResult(null, problems);
        }

        double mintick = options.MinTick;
        if (!(mintick > 0) || double.IsNaN(mintick) || double.IsInfinity(mintick))
            mintick = options.SymbolInfo?.Mintick ?? double.NaN;

        var declaration = PineStrategyDeclaration.Read(bound, mintick, fillRules);
        problems.AddRange(declaration.Refusals);

        foreach (string name in PineIndicatorProvider.CollectUsedNames(bound).OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!name.StartsWith("strategy.", StringComparison.Ordinal)) continue;
            if (SupportedStrategyNames.Contains(name)) continue;
            AddProblem(problems, $"{name} is not available yet.");
        }
        foreach (var call in CollectCalls(bound.Tree))
        {
            string? name = call.Callee switch
            {
                PineNameExpression n => n.Name,
                PineMemberExpression m when m.Target is PineNameExpression root => root.Name + "." + m.Name,
                _ => null,
            };
            if (name is not ("strategy.close" or "strategy.close_all")) continue;
            foreach (var arg in call.Arguments)
            {
                if (arg.Name != "immediately") continue;
                if (arg.Value is PineLiteralExpression { Kind: PineLiteralKind.Bool, Value: true } ||
                    arg.Value is PineNameExpression { Name: "true" })
                    AddProblem(problems, "immediately is not available yet.");
            }
        }

        var runner = PineRunner.Create(bound, options);
        foreach (var u in runner.Unsupported)
        {
            if (u.Name.StartsWith("strategy.", StringComparison.Ordinal)) continue;
            AddProblem(problems, $"{u.Name} is not available yet.");
        }

        if (problems.Count > 0)
            return new CreationResult(null, problems, declaration.Properties);

        var strategy = new PineStrategy(runner, declaration.Properties,
            PineTimeZones.FindZone(PineTimeZones.EffectiveTimeZone(options)));
        if (CurrencyNote(declaration.Currency, options.SymbolInfo?.Currency) is { } note) strategy._notes.Add(note);
        return new CreationResult(strategy, problems, declaration.Properties);
    }

    // strategy(currency=) is read but not acted on: TradingView converts each trade's money at a rate, and
    // a backtest has no other pair's bars yet. Said only when the chart's currency is known and differs
    // (an AAPL chart has none, as the terminal's stock symbols carry no currency).
    internal static string? CurrencyNote(string? asked, string? chart)
    {
        if (asked is null || string.IsNullOrWhiteSpace(chart)) return null;
        if (string.Equals(asked, chart, StringComparison.OrdinalIgnoreCase)) return null;
        return $"The script asks for results in {asked}. The chart is priced in {chart}, so results are in {chart}. " +
               "They are not converted.";
    }

    private static void AddProblem(List<string> problems, string sentence)
    {
        if (!problems.Contains(sentence, StringComparer.Ordinal)) problems.Add(sentence);
    }

    public void OnBar(IStrategyContext context, StrategyMarket market)
    {
        if (_runner.Error is not null)
        {
            Stop(context);
            return;
        }
        _runner.AttachStrategyContext(context);
        _runner.CloseBar(ToPineBar(market.Bar));
        if (_runner.Error is not null) Stop(context);
    }

    public void OnFill(IStrategyContext context, FillInfo fill) { }

    /// <summary>The exit reason of a trade closed because the script stopped.</summary>
    internal const string StoppedReason = "Script stopped";

    // A script that stops places nothing more, so what it left must not run on without it: a trade it had
    // open ran to the end of the data and counted in the results (2026-12-26). Its orders are cancelled and
    // its position closed, as strategy.cancel_all and strategy.close_all would on that bar, so the results
    // cover the bars up to the stop.
    private void Stop(IStrategyContext context)
    {
        if (_errorRecorded || _runner.Error is null) return;
        _errorRecorded = true;
        StoppedOnBar = _runner.Error.BarIndex;
        bool open = context.PositionSize != 0;
        _notes.Add(StopNote(_runner.Error, open ? (Properties.FillOnBarClose ? "that bar's close" : "the next bar's open") : null));
        foreach (string id in _runner.Context?.StrategyOrderIds.ToList() ?? new List<string>())
            context.Cancel(new CancelOrder(id));
        if (open) context.CloseAll(StoppedReason);
    }

    /// <summary>The bar the script stopped on (its bar_index), or null while it runs; -1 when the error
    /// names no bar.</summary>
    public int? StoppedOnBar { get; private set; }

    // Bar first, then why, then what became of the position (wording from the accessibility lead's review,
    // 2026-12-26). The runtime words a time limit for a live chart ("The update took more than 100
    // milliseconds"); a backtest bar is not an update.
    internal static string StopNote(PineRuntimeError error, string? closedAt)
    {
        string bar = error.BarIndex.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        string message = error.Message;
        string located = $", on bar {bar}.";
        if (error.BarIndex >= 0 && message.EndsWith(located, StringComparison.Ordinal)) message = message[..^located.Length];
        message = message.TrimEnd('.', ' ');
        const string update = "The update took ", steps = "The script ran ", oneBar = "One bar took ", busy = "The computer ";
        if (error.Code == PineErrorCodes.TimeBudget && message.StartsWith(update, StringComparison.Ordinal))
            message = "one bar took " + message[update.Length..];
        else if (error.Code == PineErrorCodes.BarTimeBudget && message.StartsWith(oneBar, StringComparison.Ordinal))
            message = "one bar took " + message[oneBar.Length..];
        else if (error.Code == PineErrorCodes.ServerBusy && message.StartsWith(busy, StringComparison.Ordinal))
            message = "the computer " + message[busy.Length..];
        else if (error.Code == PineErrorCodes.StepBudget && message.StartsWith(steps, StringComparison.Ordinal))
            message = "it ran " + message[steps.Length..];
        string end = message.EndsWith('!') || message.EndsWith('?') ? "" : ".";
        string text = error.BarIndex >= 0
            ? $"The script stopped on bar {bar}: {message}{end}"
            : $"The script stopped: {message}{end}";
        return closedAt is null ? text : $"{text} Its open position was closed at {closedAt}.";
    }

    private static PineBar ToPineBar(Ohlcv bar)
    {
        long time = new DateTimeOffset(DateTime.SpecifyKind(bar.Date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        return new PineBar(time, bar.Open, bar.High, bar.Low, bar.Close, bar.Volume);
    }

    private static IEnumerable<PineCallExpression> CollectCalls(object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            object? current = stack.Pop();
            if (current is null || current is string || current is SourceSpan) continue;
            if (current is PineCallExpression call) yield return call;
            if (!seen.Add(current)) continue;
            if (current is System.Collections.IEnumerable seq)
            {
                foreach (var item in seq)
                    if (item is PineNode) stack.Push(item);
                continue;
            }
            Type type = current.GetType();
            if (!type.Namespace?.StartsWith("AccessibleTrader.Core.PineScript", StringComparison.Ordinal) ?? true)
                continue;
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.GetIndexParameters().Length != 0) continue;
                object? value;
                try { value = prop.GetValue(current); }
                catch { continue; }
                if (value is PineNode node) stack.Push(node);
                else if (value is System.Collections.IEnumerable items && value is not string)
                    foreach (var item in items)
                        if (item is PineNode) stack.Push(item);
            }
        }
    }
}
