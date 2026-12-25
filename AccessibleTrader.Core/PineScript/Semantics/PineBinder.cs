using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed partial class PineBinder
{
    private readonly PineSyntaxTree _tree;
    private readonly int _version;
    private readonly PineBuiltins _builtins;
    private readonly List<PineDiagnostic> _diagnostics = new();
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly Dictionary<PineExpression, PineValueType> _types =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineNode, PineSymbol> _symbols =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineCallExpression, PineCallBinding> _callBindings =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineNode, IReadOnlyList<PineSymbol>> _declarationSymbols =
        new(ReferenceEqualityComparer.Instance);
    private readonly PineScope _global = new(null);
    private readonly List<PineScope> _scopes = new();
    private readonly HashSet<string> _everAssigned = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(SourceSpan Span, bool IsFunction)>> _allDeclarations =
        new(StringComparer.Ordinal);
    private readonly HashSet<PineFunctionInfo> _allFunctions = new(ReferenceEqualityComparer.Instance);
    private readonly List<PineFunctionInfo> _bindingStack = new();

    private int _lookupLimit = int.MaxValue;
    private int _blockDepth;
    private int _loopDepth;
    private int _functionDepth;
    private PineFunctionInfo? _currentFunction;
    private PineScriptKind _kind;
    private bool _dynamicRequests = true;
    private PineCallExpression? _firstDeclarationCall;
    private int _firstDeclarationLine;
    private bool _sawDeclaration;

    private PineScope CurrentScope => _scopes[^1];
    internal int Version => _version;

    private PineBinder(PineSyntaxTree tree, IPineLibrarySource? libraries = null, string typePrefix = "",
        IReadOnlyList<string>? importChain = null)
    {
        _tree = tree;
        _version = tree.Version ?? 5;
        _builtins = PineBuiltins.Instance;
        _librarySource = libraries;
        _typePrefix = typePrefix;
        _importChain = importChain ?? Array.Empty<string>();
    }

    public static PineBoundScript Bind(PineSyntaxTree tree) => Bind(tree, null);

    /// <summary>Binds a script whose imports are looked up in <paramref name="libraries"/>.</summary>
    public static PineBoundScript Bind(PineSyntaxTree tree, IPineLibrarySource? libraries)
    {
        var binder = new PineBinder(tree, libraries);
        return binder.Run();
    }

    private PineBoundScript Run()
    {
        _scopes.Add(_global);
        Prescan();
        BindStatements(_tree.Statements, topLevel: true);
        if (!_sawDeclaration)
        {
            Report(PineDiagnosticCodes.MissingDeclaration,
                "The script needs an indicator, strategy or library declaration, for example indicator(\"My script\").",
                SourceSpan.EmptyAt(0, 1, 1));
        }

        BindUncalledFunctions();
        CheckLibraryRules();
        ReportLateLibraryProblems();

        var ordered = _diagnostics.OrderBy(d => d.Span.Start).ThenBy(d => d.Code, StringComparer.Ordinal).ToList();
        var bound = new PineBoundScript(_types, _symbols, _callBindings, _declarationSymbols)
        {
            Tree = _tree,
            Version = _version,
            Kind = _kind,
            Diagnostics = ordered,
            Libraries = CollectLibraries(),
        };
        MergeLibraryBindings(bound);
        return bound;
    }

    private void Prescan()
    {
        foreach (var statement in _tree.Statements)
        {
            ScanStatement(statement, topLevel: true);
        }

        foreach (var statement in _tree.Statements)
        {
            if (statement is not PineExpressionStatement { Expression: PineCallExpression call }) continue;
            string? name = DottedName(call.Callee);
            if (name is not ("indicator" or "strategy" or "library")) continue;
            _firstDeclarationCall = call;
            _firstDeclarationLine = call.Span.Line;
            _kind = name switch
            {
                "indicator" => PineScriptKind.Indicator,
                "strategy" => PineScriptKind.Strategy,
                _ => PineScriptKind.Library,
            };
            _dynamicRequests = _version == 6;
            foreach (var arg in call.Arguments)
            {
                if (arg.Name == "dynamic_requests" && arg.Value is PineLiteralExpression
                    { Kind: PineLiteralKind.Bool, Value: bool b })
                    _dynamicRequests = b;
            }
            break;
        }
    }

    private void ScanStatement(PineStatement statement, bool topLevel)
    {
        switch (statement)
        {
            case PineVariableDeclaration decl:
                RecordDeclaration(decl.Name, decl.NameSpan, false);
                ScanExpression(decl.Value);
                break;
            case PineTupleDeclaration tuple:
                for (int i = 0; i < tuple.Names.Count; i++)
                {
                    var span = i < tuple.NameSpans.Count ? tuple.NameSpans[i] : tuple.Span;
                    RecordDeclaration(tuple.Names[i], span, false);
                }
                ScanExpression(tuple.Value);
                break;
            case PineReassignment reassign:
                if (reassign.Target is PineNameExpression name) _everAssigned.Add(name.Name);
                ScanExpression(reassign.Target);
                ScanExpression(reassign.Value);
                break;
            case PineCompoundAssignment compound:
                if (compound.Target is PineNameExpression cname) _everAssigned.Add(cname.Name);
                ScanExpression(compound.Target);
                ScanExpression(compound.Value);
                break;
            case PineExpressionStatement exprStmt:
                ScanExpression(exprStmt.Expression);
                break;
            case PineBlockStatement block:
                foreach (var s in block.Statements) ScanStatement(s, false);
                break;
            case PineFunctionDeclaration func:
                RecordDeclaration(func.Name, func.NameSpan, true);
                foreach (var p in func.Parameters)
                {
                    if (p.Default is not null) ScanExpression(p.Default);
                }
                ScanStatement(func.Body, false);
                break;
            case PineTypeDeclaration typeDecl:
                RecordDeclaration(typeDecl.Name, typeDecl.NameSpan, false);
                foreach (var f in typeDecl.Fields)
                {
                    RecordDeclaration(f.Name, f.NameSpan, false);
                    if (f.Default is not null) ScanExpression(f.Default);
                }
                break;
            case PineEnumDeclaration enumDecl:
                RecordDeclaration(enumDecl.Name, enumDecl.NameSpan, false);
                foreach (var m in enumDecl.Members)
                {
                    if (m.Value is not null) ScanExpression(m.Value);
                }
                break;
            case PineImportStatement import:
                if (!string.IsNullOrEmpty(import.Alias))
                    RecordDeclaration(import.Alias, import.Span, false);
                else
                    RecordDeclaration(import.Library, import.Span, false);
                break;
        }
    }

    private void ScanExpression(PineExpression expression)
    {
        switch (expression)
        {
            case PineMemberExpression member:
                ScanExpression(member.Target);
                break;
            case PineCallExpression call:
                ScanExpression(call.Callee);
                foreach (var a in call.Arguments) ScanExpression(a.Value);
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
                ScanStatement(ifExpr.Then, false);
                foreach (var elif in ifExpr.ElseIfs)
                {
                    ScanExpression(elif.Condition);
                    ScanStatement(elif.Body, false);
                }
                if (ifExpr.Else is not null) ScanStatement(ifExpr.Else, false);
                break;
            case PineSwitchExpression switchExpr:
                if (switchExpr.Subject is not null) ScanExpression(switchExpr.Subject);
                foreach (var c in switchExpr.Cases)
                {
                    if (c.Pattern is not null) ScanExpression(c.Pattern);
                    ScanStatement(c.Body, false);
                }
                if (switchExpr.Default is not null) ScanStatement(switchExpr.Default.Body, false);
                break;
            case PineForToExpression forTo:
                ScanExpression(forTo.From);
                ScanExpression(forTo.To);
                if (forTo.By is not null) ScanExpression(forTo.By);
                ScanStatement(forTo.Body, false);
                break;
            case PineForInExpression forIn:
                ScanExpression(forIn.Collection);
                ScanStatement(forIn.Body, false);
                break;
            case PineWhileExpression whileExpr:
                ScanExpression(whileExpr.Condition);
                ScanStatement(whileExpr.Body, false);
                break;
        }
    }

    private void RecordDeclaration(string name, SourceSpan span, bool isFunction)
    {
        if (!_allDeclarations.TryGetValue(name, out var list))
        {
            list = new List<(SourceSpan, bool)>();
            _allDeclarations[name] = list;
        }
        list.Add((span, isFunction));
    }

    private (int Line, bool IsFunction)? FindDeclarationBelow(string name, int afterOffset, bool wantFunction)
    {
        if (!_allDeclarations.TryGetValue(name, out var list)) return null;
        SourceSpan? best = null;
        bool bestFunc = false;
        foreach (var (span, isFunction) in list)
        {
            if (span.Start <= afterOffset) continue;
            if (wantFunction && !isFunction) continue;
            if (best is null || span.Start < best.Value.Start)
            {
                best = span;
                bestFunc = isFunction;
            }
        }
        return best is null ? null : (best.Value.Line, bestFunc);
    }

    internal void Report(string code, string message, SourceSpan span)
    {
        string key = code + ":" + span.Start.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!_reported.Add(key)) return;
        _diagnostics.Add(new PineDiagnostic(code, message, span));
    }

    private void SetType(PineExpression expression, PineValueType type) => _types[expression] = type;

    private PineValueType GetType(PineExpression expression) =>
        _types.TryGetValue(expression, out var type) ? type : PineValueType.ErrorType;

    private void SetSymbol(PineNode node, PineSymbol symbol) => _symbols[node] = symbol;

    internal void SetDeclarationSymbols(PineNode node, IReadOnlyList<PineSymbol> symbols) =>
        _declarationSymbols[node] = symbols;

    internal void RecordCallBinding(
        PineCallExpression call,
        PineCallBindingKind kind,
        PineFunctionInfo? function,
        PineBuiltinFunction? builtin,
        int overloadIndex,
        PineExpression? receiver,
        CallableForm form,
        MatchOutcome outcome)
    {
        var arguments = new PineExpression?[form.Parameters.Count];
        var variadic = new List<PineExpression>();
        foreach (var (arg, param, _, paramIndex) in outcome.Pairs)
        {
            if (param.Variadic)
            {
                if (arg.Expr is not null) variadic.Add(arg.Expr);
            }
            else if (paramIndex >= 0 && paramIndex < arguments.Length)
            {
                arguments[paramIndex] = arg.Expr;
            }
        }
        _callBindings[call] = new PineCallBinding
        {
            Kind = kind,
            Function = function,
            Builtin = builtin,
            OverloadIndex = overloadIndex,
            Receiver = receiver,
            Arguments = arguments,
            VariadicArguments = variadic,
        };
    }

    private void PushScope()
    {
        _scopes.Add(new PineScope(CurrentScope));
    }

    private void PopScope()
    {
        if (_scopes.Count > 1) _scopes.RemoveAt(_scopes.Count - 1);
    }

    private PineSymbol? LookupSymbol(string name)
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            var scope = _scopes[i];
            if (!scope.Symbols.TryGetValue(name, out var symbol)) continue;
            if (scope == _global && symbol.DeclarationOffset > _lookupLimit) continue;
            return symbol;
        }
        return null;
    }

    private PineSymbol? LookupFunctionSymbol(string name)
    {
        for (int i = _scopes.Count - 1; i >= 0; i--)
        {
            var scope = _scopes[i];
            if (!scope.Functions.TryGetValue(name, out var symbol)) continue;
            if (scope == _global && symbol.DeclarationOffset > _lookupLimit) continue;
            return symbol;
        }
        return null;
    }

    private PineSymbol? Declare(PineScope scope, string name, PineSymbol symbol, SourceSpan nameSpan)
    {
        if (scope.Symbols.TryGetValue(name, out var existing))
        {
            if (symbol.Kind == PineSymbolKind.Function && existing.Kind == PineSymbolKind.Function)
            {
                return existing;
            }
            Report(PineDiagnosticCodes.AlreadyDeclared,
                $"{name} is already declared on line {existing.DeclarationSpan.Line}. To change its value, use the colon-equals sign (:=).",
                nameSpan);
            return existing;
        }
        scope.Symbols[name] = symbol;
        return symbol;
    }

    private static string? DottedName(PineExpression expression) => expression switch
    {
        PineNameExpression name => name.Name,
        PineMemberExpression member => DottedName(member.Target) is { } prefix
            ? prefix + "." + member.Name
            : null,
        _ => null,
    };

    private static string CalleeDisplayName(PineExpression expression) =>
        DottedName(expression) ?? expression.Span.ToString();

    private static PineQualifier Strongest(PineQualifier a, PineQualifier b) => a > b ? a : b;
}
