using System.Globalization;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.PineScript.Host;

public sealed record PineStrategyDeclarationResult(
    StrategyProperties Properties,
    IReadOnlyList<string> Refusals,
    bool FoundDeclaration)
{
    /// <summary>The currency the script asks its results in (<c>currency=</c>); null when not given or NONE.</summary>
    public string? Currency { get; init; }
}

public static class PineStrategyDeclaration
{
    public static PineStrategyDeclarationResult Read(
        string source, double mintick, FillRules fillRules = FillRules.Terminal)
    {
        var tree = PineParser.Parse(source ?? string.Empty);
        if (tree.Diagnostics.Count > 0)
        {
            return new PineStrategyDeclarationResult(
                new StrategyProperties(FillRules: fillRules),
                tree.Diagnostics.Select(d => $"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}").ToList(),
                false);
        }
        var bound = PineBinder.Bind(tree);
        return Read(bound, mintick, fillRules);
    }

    public static PineStrategyDeclarationResult Read(
        PineBoundScript bound, double mintick, FillRules fillRules = FillRules.Terminal)
    {
        var refusals = new List<string>();
        var call = FindDeclaration(bound);
        if (call is null)
        {
            return new PineStrategyDeclarationResult(
                new StrategyProperties(FillRules: fillRules),
                new List<string> { "The script has no strategy declaration." },
                false);
        }

        var constants = CollectConstants(bound);
        var args = ReadArguments(bound, call, constants, refusals);

        // The defaults differ by version. TradingView's v6 reference: percent_of_equity, 100 and
        // capital 100000. The v5 reference (our catalogue): fixed, 1 and capital 1000000. Not yet
        // checked against a TradingView trade list.
        bool v6 = bound.Version >= 6;
        double capital = Number(args, "initial_capital", v6 ? 100_000 : 1_000_000, refusals);
        SizeMode sizeMode = ReadSizeMode(args, refusals, v6);
        double sizeValue = Number(args, "default_qty_value", v6 ? 100 : 1, refusals);
        int pyramiding = (int)Math.Truncate(Number(args, "pyramiding", 0, refusals));
        CommissionKind commissionKind = ReadCommissionKind(args, refusals);
        double commissionValue = Number(args, "commission_value", 0, refusals);
        double commissionRate = commissionKind == CommissionKind.Percent
            ? commissionValue / 100.0
            : commissionValue;
        double slippageTicks = Number(args, "slippage", 0, refusals);
        double slippagePrice = 0;
        if (slippageTicks > 0)
        {
            if (mintick > 0 && !double.IsNaN(mintick) && !double.IsInfinity(mintick))
                slippagePrice = slippageTicks * mintick;
            else
                refusals.Add("slippage is given in ticks and this symbol's tick size is not known.");
        }
        bool fillOnBarClose = Bool(args, "process_orders_on_close", false, refusals);

        RefuseTrue(args, "calc_on_every_tick", refusals);
        RefuseTrue(args, "calc_on_order_fills", refusals);
        RefuseTrue(args, "use_bar_magnifier", refusals);
        bool closeOldestFirst = ReadCloseOldestFirst(args, refusals);
        RefuseNonZero(args, "backtest_fill_limits_assumption", refusals);
        RefuseMargin(args, "margin_long", refusals);
        RefuseMargin(args, "margin_short", refusals);

        var properties = new StrategyProperties(
            Capital: capital,
            SizeMode: sizeMode,
            SizeValue: sizeValue,
            CommissionRate: commissionRate,
            SlippagePercent: slippagePrice,
            SpreadPercent: 0,
            PyramidingLimit: Math.Max(1, pyramiding),
            FillOnBarClose: fillOnBarClose,
            FillRules: fillRules,
            CommissionKind: commissionKind,
            SlippageUnit: SlippageUnit.PriceUnits)
        {
            // TradingView probes on the same bars: a v5 script with no margin arguments took every
            // entry (margin 0); the same logic with margin_long/short=100, and v6's default, skipped
            // the ones it could not pay for.
            MarginLong = Number(args, "margin_long", v6 ? 100 : 0, refusals),
            MarginShort = Number(args, "margin_short", v6 ? 100 : 0, refusals),
            Mintick = mintick > 0 && !double.IsNaN(mintick) && !double.IsInfinity(mintick) ? mintick : 0.0,
            CloseOldestFirst = closeOldestFirst,
        };

        return new PineStrategyDeclarationResult(properties, refusals, true)
        {
            Currency = ReadCurrency(args, refusals),
        };
    }

    private static bool TryEvaluate(PineExpression expression, PineBoundScript bound,
        IReadOnlyDictionary<string, object?> constants, out object? value)
    {
        value = null;
        switch (expression)
        {
            case PineLiteralExpression literal:
                value = literal.Value is long l ? (double)l
                    : literal.Value is int i ? (double)i
                    : literal.Value is double d ? d
                    : literal.Value;
                return true;
            case PineMemberExpression member:
            {
                if (bound.SymbolOf(member)?.BuiltinValue is { } builtin)
                {
                    value = builtin.Name;
                    return true;
                }
                string? dot = DotName(member);
                if (dot is not null && constants.TryGetValue(dot, out value)) return true;
                if (dot is not null) { value = dot; return true; }
                return false;
            }
            case PineNameExpression name:
                if (constants.TryGetValue(name.Name, out value)) return true;
                if (bound.SymbolOf(name)?.BuiltinValue is { } builtinName)
                {
                    value = builtinName.Name;
                    return true;
                }
                if (name.Name == "true") { value = true; return true; }
                if (name.Name == "false") { value = false; return true; }
                return false;
            case PineUnaryExpression unary:
                if (!TryEvaluate(unary.Operand, bound, constants, out var operand)) return false;
                if (unary.Operator == "-" && TryNumber(operand, out double n)) { value = -n; return true; }
                if (unary.Operator == "+" && TryNumber(operand, out double p)) { value = p; return true; }
                if (unary.Operator == "!" && operand is bool b) { value = !b; return true; }
                return false;
            case PineBinaryExpression binary:
                if (!TryEvaluate(binary.Left, bound, constants, out var left) ||
                    !TryEvaluate(binary.Right, bound, constants, out var right)) return false;
                return TryBinary(binary.Operator, left, right, out value);
            case PineTernaryExpression ternary:
                if (!TryEvaluate(ternary.Condition, bound, constants, out var cond) || cond is not bool truth)
                    return false;
                return TryEvaluate(truth ? ternary.WhenTrue : ternary.WhenFalse, bound, constants, out value);
            default:
                return false;
        }
    }

    private static bool TryBinary(string op, object? left, object? right, out object? value)
    {
        value = null;
        if (left is bool lb && right is bool rb && op is "==" or "!=" or "and" or "or")
        {
            value = op switch
            {
                "==" => lb == rb,
                "!=" => lb != rb,
                "and" => lb && rb,
                _ => lb || rb,
            };
            return true;
        }
        if (left is string ls && right is string rs && op is "==" or "!=")
        {
            value = op == "==" ? ls == rs : ls != rs;
            return true;
        }
        if (!TryNumber(left, out double a) || !TryNumber(right, out double b)) return false;
        switch (op)
        {
            case "+": value = a + b; return true;
            case "-": value = a - b; return true;
            case "*": value = a * b; return true;
            case "/": value = b == 0 ? double.NaN : a / b; return true;
            case "%": value = b == 0 ? double.NaN : a % b; return true;
            case "==": value = a == b; return true;
            case "!=": value = a != b; return true;
            case "<": value = a < b; return true;
            case "<=": value = a <= b; return true;
            case ">": value = a > b; return true;
            case ">=": value = a >= b; return true;
        }
        return false;
    }

    private static bool TryNumber(object? value, out double number)
    {
        switch (value)
        {
            case double d: number = d; return true;
            case long l: number = l; return true;
            case int i: number = i; return true;
            case float f: number = f; return true;
            default: number = double.NaN; return false;
        }
    }

    private static PineCallExpression? FindDeclaration(PineBoundScript bound)
    {
        PineCallExpression? found = null;
        void Visit(PineNode? node)
        {
            if (found is not null || node is null) return;
            if (node is PineCallExpression call)
            {
                string? callee = call.Callee switch
                {
                    PineNameExpression n => n.Name,
                    PineMemberExpression m => DotName(m),
                    _ => null,
                };
                if (callee == "strategy")
                {
                    found = call;
                    return;
                }
                foreach (var arg in call.Arguments) Visit(arg.Value);
                return;
            }
            switch (node)
            {
                case PineStatement statement:
                    VisitStatement(statement, Visit);
                    break;
            }
        }
        VisitStatements(bound.Tree.Statements, Visit);
        return found;
    }

    private static void VisitStatements(IReadOnlyList<PineStatement> statements, Action<PineNode?> visit)
    {
        foreach (var s in statements)
        {
            switch (s)
            {
                case PineVariableDeclaration d: visit(d.Value); break;
                case PineTupleDeclaration t: visit(t.Value); break;
                case PineReassignment r: visit(r.Value); break;
                case PineCompoundAssignment c: visit(c.Value); break;
                case PineExpressionStatement e: visit(e.Expression); break;
                case PineBlockStatement b: VisitStatements(b.Statements, visit); break;
                case PineFunctionDeclaration f: VisitStatements(new[] { f.Body }, visit); break;
            }
        }
    }

    private static void VisitStatement(PineStatement statement, Action<PineNode?> visit)
    {
        VisitStatements(new[] { statement }, visit);
    }

    private static string? DotName(PineMemberExpression member)
    {
        if (member.Target is PineNameExpression root) return root.Name + "." + member.Name;
        if (member.Target is PineMemberExpression inner)
        {
            string? prefix = DotName(inner);
            return prefix is null ? null : prefix + "." + member.Name;
        }
        return null;
    }

    private static Dictionary<string, object?> CollectConstants(PineBoundScript bound)
    {
        var map = new Dictionary<string, object?>(StringComparer.Ordinal);
        void AddStatements(IReadOnlyList<PineStatement> statements)
        {
            foreach (var s in statements)
            {
                if (s is PineVariableDeclaration decl && TryEvaluate(decl.Value, bound, map, out var value))
                    map[decl.Name] = value;
                else if (s is PineBlockStatement block)
                    AddStatements(block.Statements);
            }
        }
        AddStatements(bound.Tree.Statements);
        return map;
    }

    private static Dictionary<string, object?> ReadArguments(
        PineBoundScript bound, PineCallExpression call, IReadOnlyDictionary<string, object?> constants,
        List<string> refusals)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var function = PineBuiltins.Instance.FindFunction("strategy");
        var overload = function?.OverloadsFor(bound.Version).FirstOrDefault();
        var parameterNames = overload?.Parameters.Select(p => p.Name).ToList() ?? new List<string>();
        for (int i = 0; i < call.Arguments.Count; i++)
        {
            var arg = call.Arguments[i];
            string? name = arg.Name ?? (i < parameterNames.Count ? parameterNames[i] : null);
            if (name is null) continue;
            if (TryEvaluate(arg.Value, bound, constants, out var value))
                result[name] = value;
            else
                refusals.Add($"The {name} argument of strategy could not be read as a constant.");
        }
        return result;
    }

    private static double Number(IReadOnlyDictionary<string, object?> args, string name,
        double fallback, List<string> refusals)
    {
        if (!args.TryGetValue(name, out var value)) return fallback;
        if (TryNumber(value, out double number)) return number;
        refusals.Add($"The {name} argument of strategy must be a number.");
        return fallback;
    }

    private static bool Bool(IReadOnlyDictionary<string, object?> args, string name,
        bool fallback, List<string> refusals)
    {
        if (!args.TryGetValue(name, out var value)) return fallback;
        if (value is bool b) return b;
        refusals.Add($"The {name} argument of strategy must be true or false.");
        return fallback;
    }

    private static SizeMode ReadSizeMode(IReadOnlyDictionary<string, object?> args, List<string> refusals,
        bool v6)
    {
        string? name = args.TryGetValue("default_qty_type", out var v) ? v as string : null;
        if (name is null) return v6 ? SizeMode.PercentOfEquity : SizeMode.FixedQuantity;
        if (name == "strategy.fixed") return SizeMode.FixedQuantity;
        if (name == "strategy.cash") return SizeMode.FixedCash;
        if (name == "strategy.percent_of_equity") return SizeMode.PercentOfEquity;
        refusals.Add($"default_qty_type {name} is not available yet.");
        return SizeMode.FixedQuantity;
    }

    private static CommissionKind ReadCommissionKind(IReadOnlyDictionary<string, object?> args,
        List<string> refusals)
    {
        string? name = args.TryGetValue("commission_type", out var v) ? v as string : null;
        if (name is null or "strategy.commission.percent") return CommissionKind.Percent;
        if (name is "strategy.commission.cash_per_contract") return CommissionKind.PerUnit;
        if (name is "strategy.commission.cash_per_order") return CommissionKind.PerOrder;
        refusals.Add($"commission_type {name} is not available yet.");
        return CommissionKind.Percent;
    }

    // currency.USD reads as its builtin name; a plain "USD" is allowed too. currency.NONE (TradingView's
    // default) means the chart's own currency.
    private static string? ReadCurrency(IReadOnlyDictionary<string, object?> args, List<string> refusals)
    {
        if (!args.TryGetValue("currency", out var value)) return null;
        if (value is not string text || string.IsNullOrWhiteSpace(text))
        {
            refusals.Add("The currency argument of strategy must be a currency, such as currency.USD.");
            return null;
        }
        string code = text.StartsWith("currency.", StringComparison.Ordinal) ? text["currency.".Length..] : text.Trim();
        return string.Equals(code, "NONE", StringComparison.OrdinalIgnoreCase) ? null : code.ToUpperInvariant();
    }

    private static void RefuseTrue(IReadOnlyDictionary<string, object?> args, string name,
        List<string> refusals)
    {
        if (args.TryGetValue(name, out var value) && value is bool b && b)
            refusals.Add($"{name} is not available yet.");
    }

    // close_entries_rule: "FIFO" (TradingView's default) closes the oldest trades first, "ANY" the named entry's.
    private static bool ReadCloseOldestFirst(IReadOnlyDictionary<string, object?> args, List<string> refusals)
    {
        if (!args.TryGetValue("close_entries_rule", out var value)) return true;
        if (value is string s && string.Equals(s, "FIFO", StringComparison.OrdinalIgnoreCase)) return true;
        if (value is string a && string.Equals(a, "ANY", StringComparison.OrdinalIgnoreCase)) return false;
        refusals.Add("The close_entries_rule argument of strategy must be \"FIFO\" or \"ANY\".");
        return true;
    }

    private static void RefuseNonZero(IReadOnlyDictionary<string, object?> args, string name,
        List<string> refusals)
    {
        if (args.TryGetValue(name, out var value) && TryNumber(value, out double number) && number != 0)
            refusals.Add($"{name} is not available yet.");
    }

    private static void RefuseMargin(IReadOnlyDictionary<string, object?> args, string name,
        List<string> refusals)
    {
        if (args.TryGetValue(name, out var value) && TryNumber(value, out double number) &&
            number != 0 && number != 100)
            refusals.Add($"{name} is not available yet.");
    }
}
