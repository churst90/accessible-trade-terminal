using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal sealed class LowerScope
{
    public LowerScope(PineFrameLayout layout, bool isFunction, LowerScope? global = null)
    {
        Layout = layout;
        IsFunction = isFunction;
        Global = global ?? this;
    }

    public PineFrameLayout Layout { get; }
    public bool IsFunction { get; }
    public LowerScope Global { get; }
    public Dictionary<PineSymbol, int> Slots { get; } = new();

    public int Allocate(PineSymbol? symbol, PineValueType? type, bool varip = false, string? name = null)
    {
        if (symbol is not null && Slots.TryGetValue(symbol, out int existing)) return existing;
        int slot = Layout.AddSlot(type, varip, name ?? symbol?.Name);
        if (symbol is not null) Slots[symbol] = slot;
        return slot;
    }

    public bool TryResolve(PineSymbol symbol, out bool isGlobal, out int slot)
    {
        if (Slots.TryGetValue(symbol, out slot))
        {
            isGlobal = false;
            return true;
        }
        if (IsFunction && Global.Slots.TryGetValue(symbol, out slot))
        {
            isGlobal = true;
            return true;
        }
        int byName = FindByName(Layout, symbol.Name);
        if (byName >= 0)
        {
            slot = byName;
            isGlobal = false;
            return true;
        }
        if (IsFunction)
        {
            byName = FindByName(Global.Layout, symbol.Name);
            if (byName >= 0)
            {
                slot = byName;
                isGlobal = true;
                return true;
            }
        }
        slot = -1;
        isGlobal = false;
        return false;
    }

    private static int FindByName(PineFrameLayout layout, string name)
    {
        for (int i = layout.SlotNames.Count - 1; i >= 0; i--)
            if (layout.SlotNames[i] == name) return i;
        return -1;
    }
}

public sealed partial class PineLowering
{
    private static readonly HashSet<string> SupportedValues = new(StringComparer.Ordinal)
    {
        "na", "timeframe.multiplier", "timeframe.period", "bar_index",
        "open", "high", "low", "close", "volume", "time", "hl2", "hlc3", "ohlc4", "hlcc4",
        "barstate.isfirst", "barstate.islast", "barstate.ishistory", "barstate.isrealtime",
        "barstate.isnew", "barstate.isconfirmed", "barstate.islastconfirmedhistory",
    };

    internal static bool IsSupportedValueName(string name) =>
        SupportedValues.Contains(name) || PineBuiltinRegistry.IsSupportedConstant(name) ||
        PineBuiltinRegistry.IsSupportedTaVariable(name) || PineLibraryValues.IsLibraryValueName(name) ||
        PineStrategyRuntime.IsSupportedValueName(name);

    private readonly PineBoundScript _bound;
    private readonly PineRuntimeOptions _options;
    private readonly int _version;
    private readonly PineFrameLayout _globalLayout;
    private readonly LowerScope _globalScope;
    private readonly Dictionary<string, PineTypePlan> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PineEnumValue> _enumValues = new(StringComparer.Ordinal);
    private readonly Dictionary<PineFunctionInfo, PineFunctionPlan> _plans =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineFunctionInfo, LowerScope> _planScopes =
        new(ReferenceEqualityComparer.Instance);
    private readonly List<PineFunctionPlan> _planList = new();
    private readonly Dictionary<PineCallExpression, int> _plotIds =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineCallExpression, int> _levelIds =
        new(ReferenceEqualityComparer.Instance);
    private int _nextLevelId;
    // fill() calls are numbered on their own; the id reaches the builtin as its LevelId.
    private readonly Dictionary<PineCallExpression, int> _fillIds = new(ReferenceEqualityComparer.Instance);
    private int _nextFillId;
    // request.security calls are numbered in lowering order, the same in every runner of one script.
    private int _nextRequestSite;
    // request.security calls in the script's top level, for a runner answering a request.
    private readonly List<PineUnsupported> _unsupported = new();
    private readonly HashSet<string> _unsupportedNames = new(StringComparer.Ordinal);
    private int _nextPlotId;
    // input calls get ids in source order; an untitled one takes the name of the variable it is
    // assigned to, else the function it is in (TradingView's naming, captured 2026-12-22).
    private readonly Dictionary<PineCallExpression, PineInputSite> _inputSites =
        new(ReferenceEqualityComparer.Instance);
    private int _nextInputId;
    private string? _scanName;

    private PineLowering(PineBoundScript bound, PineRuntimeOptions options)
    {
        _bound = bound;
        _options = options;
        _version = bound.Version;
        _globalLayout = new PineFrameLayout(_version);
        _globalScope = new LowerScope(_globalLayout, isFunction: false);
    }

    public static PineLoweringResult Lower(PineBoundScript bound, PineRuntimeOptions options)
    {
        options ??= new PineRuntimeOptions();
        var lowering = new PineLowering(bound, options);
        return lowering.Run();
    }

    private PineLoweringResult Run()
    {
        foreach (var statement in _bound.Tree.Statements)
            ScanStatement(statement);
        ScanLibraries();
        if (_unsupported.Count > 0)
            return new PineLoweringResult(null, _unsupported);

        // A library's needed globals run first, once per bar, in the global frame; its symbols are
        // its own objects, so they never meet the script's names.
        var globalStatements = _bound.Libraries.SelectMany(l => l.NeededGlobals)
            .Concat(_bound.Tree.Statements).ToList();
        foreach (var statement in globalStatements)
            CollectStatement(statement, _globalScope, skipFunctions: true);

        CreateFunctionPlans();
        BuildTypes();
        BuildEnums();

        foreach (var plan in _planList)
            LowerFunctionPlan(plan);

        var globalBody = LowerStatements(globalStatements, _globalScope);
        // After each bar, every request call the bar skipped is worked out (PineRequestSite.CatchUpAll).
        if (MarkRequests(_globalLayout, new HashSet<PineFrameLayout>()))
        {
            var body = globalBody;
            globalBody = frame =>
            {
                var result = body(frame);
                PineRequestSite.CatchUpAll(frame);
                return result;
            };
        }

        _globalLayout.BuildDefaults();
        foreach (var plan in _planList)
            plan.Layout.BuildDefaults();

        var program = new PineProgram
        {
            GlobalLayout = _globalLayout,
            GlobalBody = globalBody,
            Types = _types,
            PlotCount = _nextPlotId,
        };
        return new PineLoweringResult(program, Array.Empty<PineUnsupported>());
    }

    private void RecordUnsupported(string name, SourceSpan span, string? message = null)
    {
        if (!_unsupportedNames.Add(name)) return;
        if (_scanLibrary is { } library)
        {
            // The user can act only on their own script: say it at the import, naming the library's line.
            message = (message ?? $"{name} is not available in the terminal yet.") +
                $" {library.Named} uses it on its line {span.Line}.";
            span = library.Import.Span;
        }
        _unsupported.Add(new PineUnsupported(name, span, message));
    }

    private PineBoundLibrary? _scanLibrary;

    /// <summary>What a library brings in: its needed globals, its types, and the functions something
    /// binds (a library's other functions never run).</summary>
    private void ScanLibraries()
    {
        foreach (var library in _bound.Libraries)
        {
            _scanLibrary = library;
            foreach (var statement in library.NeededGlobals)
                ScanStatement(statement);
            foreach (var statement in library.Tree.Statements)
            {
                if (statement is PineTypeDeclaration) ScanStatement(statement);
                else if (statement is PineFunctionDeclaration func && IsBound(func)) ScanStatement(statement);
            }
        }
        _scanLibrary = null;
    }

    private bool IsBound(PineFunctionDeclaration func) =>
        _bound.SymbolOf(func)?.Functions.Any(f => ReferenceEquals(f.Declaration, func) && f.Cache.Count > 0) == true;

    /// <summary>Every declaration a plan can be built from: the libraries' first, then the script's.</summary>
    private IEnumerable<PineStatement> DeclarationStatements =>
        _bound.Libraries.SelectMany(l => l.Tree.Statements).Concat(_bound.Tree.Statements);

    private void CheckBuiltins(PineNode node)
    {
        var symbol = _bound.SymbolOf(node);
        if (symbol is null) return;
        if (symbol.BuiltinFunction is { } function)
        {
            if (!PineBuiltinRegistry.Has(function.Name))
                RecordUnsupported(function.Name, node.Span);
        }
        if (symbol.BuiltinValue is { } value)
        {
            bool strategyOnly = value.Name.StartsWith("strategy.", StringComparison.Ordinal) &&
                _bound.Kind != PineScriptKind.Strategy;
            if (strategyOnly || !IsSupportedValueName(value.Name))
                RecordUnsupported(value.Name, node.Span);
        }
    }

    private void ScanStatement(PineStatement statement)
    {
        switch (statement)
        {
            case PineVariableDeclaration decl:
                ScanNamed(decl.Name, decl.Value);
                break;
            case PineTupleDeclaration tuple:
                ScanExpression(tuple.Value);
                break;
            case PineReassignment reassign:
                ScanExpression(reassign.Target);
                ScanNamed((reassign.Target as PineNameExpression)?.Name ?? _scanName, reassign.Value);
                break;
            case PineCompoundAssignment compound:
                ScanExpression(compound.Target);
                ScanNamed((compound.Target as PineNameExpression)?.Name ?? _scanName, compound.Value);
                break;
            case PineExpressionStatement exprStmt:
                ScanExpression(exprStmt.Expression);
                break;
            case PineBlockStatement block:
                foreach (var child in block.Statements) ScanStatement(child);
                break;
            case PineImportStatement import when _bound.LibraryFor(import) is null:
                // An import the binder could not load has nothing behind it, so each use would run
                // as na with no word said. Refused by name (Check already says why it did not load).
                RecordUnsupported($"import {import.User}/{import.Library}/{import.Version}", import.Span,
                    $"The library {import.User}/{import.Library} version {import.Version} did not load, " +
                    "so the script cannot run. Check names the reason.");
                break;
            case PineFunctionDeclaration func:
            {
                foreach (var p in func.Parameters)
                    if (p.Default is not null) ScanExpression(p.Default);
                string? outer = _scanName;
                _scanName = func.Name;
                ScanStatement(func.Body);
                _scanName = outer;
                break;
            }
            case PineTypeDeclaration typeDecl:
                foreach (var f in typeDecl.Fields)
                    if (f.Default is not null) ScanExpression(f.Default);
                break;
            case PineEnumDeclaration enumDecl:
                foreach (var m in enumDecl.Members)
                    if (m.Value is not null) ScanExpression(m.Value);
                break;
        }
    }

    private void ScanNamed(string? name, PineExpression value)
    {
        string? outer = _scanName;
        _scanName = name;
        ScanExpression(value);
        _scanName = outer;
    }

    private void ScanInput(PineCallExpression call, string function)
    {
        var defaultExpr = call.Arguments.FirstOrDefault(a => a.Name is null or "defval")?.Value;
        string? barSeries = defaultExpr is PineNameExpression named && PineRunContext.IsBarSeriesName(named.Name)
            ? named.Name : null;
        var defaultKind = defaultExpr is null ? PineTypeKind.Float : PineOps.KindOf(_bound.TypeOf(defaultExpr));
        string kind = PineInputs.KindFor(function, defaultKind, barSeries is not null);
        _inputSites[call] = new PineInputSite
        {
            Id = _nextInputId++,
            Kind = kind,
            FallbackName = _scanName ?? "untitled",
            Line = call.Span.Line,
            SourceDefault = kind == "source" ? barSeries : null,
            EnumName = kind == "enum" && defaultExpr is not null ? _bound.TypeOf(defaultExpr)?.Name : null,
        };
    }

    private void ScanExpression(PineExpression expression)
    {
        switch (expression)
        {
            case PineCallExpression call:
                CheckBuiltins(call);
                if (!ReferenceEquals(call.Callee, call)) ScanExpression(call.Callee);
                string? outputName = _bound.CallOf(call)?.Builtin?.Name;
                if (outputName is "plot" or "plotshape" or "plotchar" or "plotarrow" or "alertcondition"
                    or "bgcolor" or "barcolor" or "plotcandle" or "plotbar")
                    _plotIds[call] = _nextPlotId++;
                else if (outputName == "hline")
                    _levelIds[call] = _nextLevelId++;
                else if (outputName == "fill")
                    _fillIds[call] = _nextFillId++;
                else if (PineInputs.IsInputFunction(outputName))
                    ScanInput(call, outputName!);
                foreach (var arg in call.Arguments) ScanExpression(arg.Value);
                break;
            case PineNameExpression name:
                CheckBuiltins(name);
                break;
            case PineMemberExpression member:
                CheckBuiltins(member);
                ScanExpression(member.Target);
                break;
            case PineHistoryExpression history:
                ScanExpression(history.Target);
                ScanExpression(history.Index);
                break;
            case PineUnaryExpression unary:
                ScanExpression(unary.Operand);
                break;
            case PineBinaryExpression binary:
                ScanExpression(binary.Left);
                ScanExpression(binary.Right);
                break;
            case PineTernaryExpression ternary:
                ScanExpression(ternary.Condition);
                ScanExpression(ternary.WhenTrue);
                ScanExpression(ternary.WhenFalse);
                break;
            case PineTupleExpression tuple:
                foreach (var item in tuple.Items) ScanExpression(item);
                break;
            case PineIfExpression ifExpr:
                ScanExpression(ifExpr.Condition);
                ScanStatement(ifExpr.Then);
                foreach (var elif in ifExpr.ElseIfs)
                {
                    ScanExpression(elif.Condition);
                    ScanStatement(elif.Body);
                }
                if (ifExpr.Else is not null) ScanStatement(ifExpr.Else);
                break;
            case PineSwitchExpression switchExpr:
                if (switchExpr.Subject is not null) ScanExpression(switchExpr.Subject);
                foreach (var c in switchExpr.Cases)
                {
                    if (c.Pattern is not null) ScanExpression(c.Pattern);
                    ScanStatement(c.Body);
                }
                if (switchExpr.Default is not null) ScanStatement(switchExpr.Default.Body);
                break;
            case PineForToExpression forTo:
                ScanExpression(forTo.From);
                ScanExpression(forTo.To);
                if (forTo.By is not null) ScanExpression(forTo.By);
                ScanStatement(forTo.Body);
                break;
            case PineForInExpression forIn:
                ScanExpression(forIn.Collection);
                ScanStatement(forIn.Body);
                break;
            case PineWhileExpression whileExpr:
                ScanExpression(whileExpr.Condition);
                ScanStatement(whileExpr.Body);
                break;
        }
    }

    private void CollectStatement(PineStatement statement, LowerScope scope, bool skipFunctions)
    {
        switch (statement)
        {
            case PineVariableDeclaration decl:
            {
                var symbols = _bound.DeclarationSymbolsOf(decl);
                if (symbols.Count > 0)
                {
                    var symbol = symbols[0];
                    scope.Allocate(symbol, symbol.Type ?? _bound.TypeOf(decl.Value),
                        decl.Mode == PineDeclarationMode.Varip, decl.Name);
                }
                CollectExpression(decl.Value, scope, skipFunctions);
                break;
            }
            case PineTupleDeclaration tuple:
            {
                foreach (var symbol in _bound.DeclarationSymbolsOf(tuple))
                    scope.Allocate(symbol, symbol.Type, name: symbol.Name);
                CollectExpression(tuple.Value, scope, skipFunctions);
                break;
            }
            case PineReassignment reassign:
                CollectExpression(reassign.Target, scope, skipFunctions);
                CollectExpression(reassign.Value, scope, skipFunctions);
                break;
            case PineCompoundAssignment compound:
                CollectExpression(compound.Target, scope, skipFunctions);
                CollectExpression(compound.Value, scope, skipFunctions);
                break;
            case PineExpressionStatement exprStmt:
                CollectExpression(exprStmt.Expression, scope, skipFunctions);
                break;
            case PineBlockStatement block:
                foreach (var child in block.Statements) CollectStatement(child, scope, skipFunctions);
                break;
            case PineFunctionDeclaration:
                break;
        }
    }

    private void CollectExpression(PineExpression expression, LowerScope scope, bool skipFunctions)
    {
        switch (expression)
        {
            case PineCallExpression call:
                foreach (var arg in call.Arguments) CollectExpression(arg.Value, scope, skipFunctions);
                break;
            case PineMemberExpression member:
                CollectExpression(member.Target, scope, skipFunctions);
                break;
            case PineHistoryExpression history:
                CollectExpression(history.Target, scope, skipFunctions);
                CollectExpression(history.Index, scope, skipFunctions);
                break;
            case PineUnaryExpression unary:
                CollectExpression(unary.Operand, scope, skipFunctions);
                break;
            case PineBinaryExpression binary:
                CollectExpression(binary.Left, scope, skipFunctions);
                CollectExpression(binary.Right, scope, skipFunctions);
                break;
            case PineTernaryExpression ternary:
                CollectExpression(ternary.Condition, scope, skipFunctions);
                CollectExpression(ternary.WhenTrue, scope, skipFunctions);
                CollectExpression(ternary.WhenFalse, scope, skipFunctions);
                break;
            case PineTupleExpression tuple:
                foreach (var item in tuple.Items) CollectExpression(item, scope, skipFunctions);
                break;
            case PineIfExpression ifExpr:
                CollectExpression(ifExpr.Condition, scope, skipFunctions);
                CollectStatement(ifExpr.Then, scope, skipFunctions);
                foreach (var elif in ifExpr.ElseIfs)
                {
                    CollectExpression(elif.Condition, scope, skipFunctions);
                    CollectStatement(elif.Body, scope, skipFunctions);
                }
                if (ifExpr.Else is not null) CollectStatement(ifExpr.Else, scope, skipFunctions);
                break;
            case PineSwitchExpression switchExpr:
                if (switchExpr.Subject is not null)
                    CollectExpression(switchExpr.Subject, scope, skipFunctions);
                foreach (var c in switchExpr.Cases)
                {
                    if (c.Pattern is not null) CollectExpression(c.Pattern, scope, skipFunctions);
                    CollectStatement(c.Body, scope, skipFunctions);
                }
                if (switchExpr.Default is not null)
                    CollectStatement(switchExpr.Default.Body, scope, skipFunctions);
                break;
            case PineForToExpression forTo:
            {
                var symbols = _bound.DeclarationSymbolsOf(forTo);
                if (symbols.Count > 0)
                    scope.Allocate(symbols[0], symbols[0].Type ?? PineValueType.Int(PineQualifier.Series),
                        name: forTo.Iterator);
                CollectExpression(forTo.From, scope, skipFunctions);
                CollectExpression(forTo.To, scope, skipFunctions);
                if (forTo.By is not null) CollectExpression(forTo.By, scope, skipFunctions);
                CollectStatement(forTo.Body, scope, skipFunctions);
                break;
            }
            case PineForInExpression forIn:
            {
                foreach (var symbol in _bound.DeclarationSymbolsOf(forIn))
                    scope.Allocate(symbol, symbol.Type, name: symbol.Name);
                CollectExpression(forIn.Collection, scope, skipFunctions);
                CollectStatement(forIn.Body, scope, skipFunctions);
                break;
            }
            case PineWhileExpression whileExpr:
                CollectExpression(whileExpr.Condition, scope, skipFunctions);
                CollectStatement(whileExpr.Body, scope, skipFunctions);
                break;
        }
    }

    private void CreateFunctionPlans()
    {
        foreach (var statement in DeclarationStatements)
        {
            if (statement is not PineFunctionDeclaration func) continue;
            var symbol = _bound.SymbolOf(func);
            if (symbol is null) continue;
            foreach (var info in symbol.Functions)
            {
                if (!ReferenceEquals(info.Declaration, func)) continue;
                if (_plans.ContainsKey(info)) continue;
                var layout = new PineFrameLayout(_version);
                var scope = new LowerScope(layout, isFunction: true, _globalScope);
                var paramSymbols = _bound.DeclarationSymbolsOf(func);
                var parameterSlots = new int[info.Parameters.Count];
                for (int i = 0; i < info.Parameters.Count; i++)
                {
                    var p = info.Parameters[i];
                    PineSymbol? paramSymbol = i < paramSymbols.Count ? paramSymbols[i] : null;
                    var type = p.DeclaredType ?? paramSymbol?.Type ?? PineValueType.AnyType;
                    int slot = scope.Allocate(paramSymbol, type, name: p.Name);
                    parameterSlots[i] = slot;
                }
                CollectStatement(info.Body, scope, skipFunctions: true);
                var plan = new PineFunctionPlan
                {
                    Info = info,
                    Layout = layout,
                    ParameterSlots = parameterSlots,
                    ParameterDefaults = new PineEval?[info.Parameters.Count],
                };
                _plans[info] = plan;
                _planScopes[info] = scope;
                _planList.Add(plan);
            }
        }
    }

    private void BuildEnums()
    {
        foreach (var statement in DeclarationStatements)
        {
            if (statement is not PineEnumDeclaration enumDecl) continue;
            string enumName = _bound.SymbolOf(enumDecl)?.EnumName ?? enumDecl.Name;
            foreach (var member in enumDecl.Members)
            {
                string title = member.Value is PineLiteralExpression
                    { Kind: PineLiteralKind.String, Value: string text }
                    ? text
                    : member.Name;
                string key = enumName + "." + member.Name;
                _enumValues[key] = new PineEnumValue(enumName, member.Name, title);
            }
        }
    }

    // Sets HasRequests on every layout that has a request call in it or under it.
    private static bool MarkRequests(PineFrameLayout layout, HashSet<PineFrameLayout> seen)
    {
        if (!seen.Add(layout)) return layout.HasRequests;
        bool has = layout.RequestSites.Count > 0;
        foreach (var child in layout.ChildLayouts)
            has |= MarkRequests(child, seen);
        layout.HasRequests = has;
        return has;
    }

    private void BuildTypes()
    {
        // chart.point is a built-in object with three fields (PineBuiltinRegistry.NewPoint makes them).
        _types["chart.point"] = new PineTypePlan
        {
            Name = "chart.point",
            FieldNames = new[] { "time", "index", "price" },
            FieldTypes = new[] { PineValueType.IntType, PineValueType.IntType, PineValueType.FloatType },
            FieldDefaults = new PineEval?[3],
            FieldVarip = new bool[3],
        };
        foreach (var statement in DeclarationStatements)
        {
            if (statement is not PineTypeDeclaration typeDecl) continue;
            var symbol = _bound.SymbolOf(typeDecl);
            if (symbol is null) continue;
            var names = new List<string>();
            var types = new List<PineValueType>();
            var defaults = new List<PineEval?>();
            var varips = new List<bool>();
            foreach (var field in symbol.Fields)
            {
                names.Add(field.Name);
                types.Add(field.Type);
                varips.Add(field.Varip);
                defaults.Add(field.Default is null ? null : LowerExpression(field.Default, _globalScope));
            }
            string typeName = symbol.UserTypeName ?? typeDecl.Name;
            _types[typeName] = new PineTypePlan
            {
                Name = typeName,
                FieldNames = names,
                FieldTypes = types,
                FieldDefaults = defaults,
                FieldVarip = varips,
            };
        }
    }

    private void LowerFunctionPlan(PineFunctionPlan plan)
    {
        var scope = _planScopes[plan.Info];
        for (int i = 0; i < plan.Info.Parameters.Count; i++)
        {
            var defaultExpr = plan.Info.Parameters[i].Default;
            if (defaultExpr is not null)
                plan.ParameterDefaults[i] = LowerExpression(defaultExpr, _globalScope);
        }
        plan.Body = LowerStatement(plan.Info.Body, scope);
    }
}
