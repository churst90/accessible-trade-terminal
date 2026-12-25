using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

// Libraries (phase 8). Each imported library is bound by its own binder, so its names, lookup
// limits and diagnostics stay its own; its user types are named "alias.Type" so they cannot meet
// the importer's. The importer reaches only what the library exports.
public sealed partial class PineBinder
{
    private const int MaxLibraryDepth = 8;

    private readonly IPineLibrarySource? _librarySource;
    private readonly string _typePrefix = "";
    private readonly IReadOnlyList<string> _importChain;
    private readonly List<PineLibraryModule> _modules = new();
    private readonly Dictionary<string, PineSymbol> _userTypes = new(StringComparer.Ordinal);
    private readonly HashSet<PineSymbol> _reassignedGlobals = new(ReferenceEqualityComparer.Instance);
    private readonly List<(PineSymbol Symbol, SourceSpan Span)> _functionGlobalUses = new();
    private readonly Dictionary<PineStatement, List<(PineSymbol Symbol, SourceSpan Span)>> _globalDeps =
        new(ReferenceEqualityComparer.Instance);
    private PineStatement? _currentTopStatement;

    private static string Named(PineImportStatement import) =>
        $"The library {import.User}/{import.Library} version {import.Version}";

    private PineLibraryModule? LoadLibrary(PineImportStatement import, string alias)
    {
        string key = PineLibrarySourceMap.Key(import.User, import.Library, import.Version);
        string named = Named(import);
        foreach (var other in _modules)
        {
            if (!string.Equals(other.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
            Report(PineDiagnosticCodes.LibraryProblem,
                $"{named} is imported twice. Import it once and use one name for it.",
                import.Span);
            return null;
        }
        if (_importChain.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            Report(PineDiagnosticCodes.LibraryProblem,
                $"{named} imports itself through other libraries.",
                import.Span);
            return null;
        }
        if (_importChain.Count >= MaxLibraryDepth)
        {
            Report(PineDiagnosticCodes.LibraryProblem,
                $"{named} is more than {MaxLibraryDepth} libraries deep.",
                import.Span);
            return null;
        }

        string? source = _librarySource?.FindSource(import.User, import.Library, import.Version);
        if (source is null)
        {
            Report(PineDiagnosticCodes.LibraryNotFound,
                $"{named} is not in your library list.",
                import.Span);
            return null;
        }

        var tree = PineParser.Parse(source);
        if (tree.Diagnostics.Count > 0)
        {
            var first = tree.Diagnostics.OrderBy(d => d.Span.Start).First();
            Report(PineDiagnosticCodes.LibraryProblem,
                $"{named} has a problem on its line {first.Span.Line}: {first.Message}",
                import.Span);
            return null;
        }
        int libraryVersion = tree.Version ?? 5;
        if (libraryVersion != _version)
        {
            Report(PineDiagnosticCodes.LibraryProblem,
                $"{named} is written in Pine Script version {libraryVersion} and this script in version {_version}. " +
                "Using a library of another version is not available in the terminal yet.",
                import.Span);
            return null;
        }

        var chain = _importChain.Append(key).ToList();
        var binder = new PineBinder(tree, _librarySource, _typePrefix + alias + ".", chain);
        var bound = binder.Run();
        if (bound.Kind != PineScriptKind.Library)
        {
            Report(PineDiagnosticCodes.LibraryProblem,
                $"{named} is not a library: its script does not declare library(...).",
                import.Span);
            return null;
        }
        if (bound.Diagnostics.Count > 0)
        {
            ReportLibraryDiagnostic(import, bound.Diagnostics[0]);
            return null;
        }

        foreach (var pair in binder._userTypes) _userTypes.TryAdd(pair.Key, pair.Value);
        var module = new PineLibraryModule
        {
            Import = import,
            Alias = alias,
            Key = key,
            Tree = tree,
            Binder = binder,
            DiagnosticsAtLoad = binder._diagnostics.Count,
        };
        _modules.Add(module);
        return module;
    }

    private void ReportLibraryDiagnostic(PineImportStatement import, PineDiagnostic diagnostic) =>
        Report(PineDiagnosticCodes.LibraryProblem,
            $"{Named(import)} has a problem on its line {diagnostic.Span.Line}: {diagnostic.Message}",
            import.Span);

    /// <summary>A library's body can meet a new problem only when this script binds it (a method on
    /// a type the library never used itself); that problem is said at the import.</summary>
    private void ReportLateLibraryProblems()
    {
        foreach (var module in _modules)
        {
            var diagnostics = module.Binder._diagnostics;
            if (diagnostics.Count > module.DiagnosticsAtLoad)
                ReportLibraryDiagnostic(module.Import, diagnostics[module.DiagnosticsAtLoad]);
        }
    }

    internal IReadOnlyList<PineFunctionInfo> ExportedFunctions(string name) =>
        _global.Functions.TryGetValue(name, out var symbol)
            ? symbol.Functions.Where(f => f.Export).ToList()
            : Array.Empty<PineFunctionInfo>();

    internal PineSymbol? ExportedType(string name) =>
        _global.Symbols.TryGetValue(name, out var symbol) &&
        symbol.DeclarationNode is PineTypeDeclaration { Export: true } or PineEnumDeclaration { Export: true }
            ? symbol
            : null;

    private IEnumerable<string> ExportNames()
    {
        foreach (var symbol in _global.Functions.Values)
            if (symbol.Functions.Any(f => f.Export)) yield return symbol.Name;
        foreach (var symbol in _global.Symbols.Values)
            if (symbol.DeclarationNode is PineTypeDeclaration { Export: true } or PineEnumDeclaration { Export: true })
                yield return symbol.Name;
    }

    private PineSymbol? FindUserType(string name) =>
        _userTypes.TryGetValue(name, out var symbol) ? symbol : LookupSymbol(name);

    private PineValueType BindLibraryCall(
        PineCallExpression call, PineMemberExpression member, string full, PineSymbol importSymbol)
    {
        if (importSymbol.Library is not { } module)
        {
            BindArguments(call);
            return PineValueType.ErrorType;
        }
        string[] parts = full.Split('.');
        if (parts.Length == 2)
        {
            var infos = module.Binder.ExportedFunctions(parts[1]);
            if (infos.Count > 0)
            {
                var args = BindArguments(call);
                return BindUserFunctionCall(call, member, infos[0].Symbol, infos, args, full);
            }
        }
        else if (parts.Length == 3 && module.Binder.ExportedType(parts[1]) is { Kind: PineSymbolKind.Type } typeSymbol)
        {
            if (parts[2] == "new") return BindTypeConstructor(call, member, typeSymbol);
            if (parts[2] == "copy") return BindTypeCopy(call, member, typeSymbol);
        }
        string wanted = string.Join('.', parts.Skip(1));
        Report(PineDiagnosticCodes.UnknownFunction,
            $"The library {importSymbol.Name} has no exported function called {wanted}." +
            PineHints.For(wanted, module.Binder.ExportNames()),
            member.Span);
        BindArguments(call);
        return PineValueType.ErrorType;
    }

    private PineValueType BindLibraryMember(PineMemberExpression member, string full, PineSymbol importSymbol)
    {
        if (importSymbol.Library is not { } module) return PineValueType.ErrorType;
        string[] parts = full.Split('.');
        var exported = parts.Length >= 2 ? module.Binder.ExportedType(parts[1]) : null;
        if (exported is { Kind: PineSymbolKind.Enum } && parts.Length == 3)
            return BindEnumMember(member, full, exported);
        if (exported is not null && parts.Length == 2)
        {
            Report(PineDiagnosticCodes.WrongKind, $"{full} is a type, not a value.", member.Span);
            return PineValueType.ErrorType;
        }
        if (exported is null && parts.Length == 2 && module.Binder.ExportedFunctions(parts[1]).Count > 0)
        {
            Report(PineDiagnosticCodes.WrongKind,
                $"{full} is a function. Call it with round brackets after the name.", member.Span);
            return PineValueType.ErrorType;
        }
        string wanted = string.Join('.', parts.Skip(1));
        Report(PineDiagnosticCodes.UnknownName,
            $"The library {importSymbol.Name} has no export called {wanted}." +
            PineHints.For(wanted, module.Binder.ExportNames()),
            member.Span);
        return PineValueType.ErrorType;
    }

    /// <summary>"L.Point" or "L.Direction" in a type position.</summary>
    private PineValueType? ResolveLibraryTypeName(PineTypeRef typeRef, PineQualifier? qualifier)
    {
        string name = typeRef.Name;
        int dot = name.IndexOf('.');
        if (dot <= 0) return null;
        if (LookupSymbol(name[..dot]) is not { Kind: PineSymbolKind.Import } importSymbol) return null;
        if (importSymbol.Library is not { } module) return PineValueType.ErrorType;
        string typeName = name[(dot + 1)..];
        switch (module.Binder.ExportedType(typeName))
        {
            case { Kind: PineSymbolKind.Type } type:
                return PineValueType.User(type.UserTypeName!, qualifier);
            case { Kind: PineSymbolKind.Enum } enumType:
                return PineValueType.Enum(enumType.EnumName!, qualifier);
        }
        Report(PineDiagnosticCodes.UnknownType,
            $"The library {importSymbol.Name} has no exported type called {typeName}." +
            PineHints.For(typeName, module.Binder.ExportNames()),
            typeRef.Span);
        return PineValueType.ErrorType;
    }

    private void AddLibraryMethods(List<PineFunctionInfo> result, string name, PineValueType receiverType)
    {
        foreach (var module in _modules)
        {
            foreach (var info in module.Binder.ExportedFunctions(name))
            {
                if (!info.Method || info.Parameters.Count == 0) continue;
                if (info.Parameters[0].DeclaredType is not { } declared) continue;
                if (TypeFits(receiverType, PineValueType.With(declared, null), out _))
                    result.Add(info);
            }
        }
    }

    /// <summary>An exported function's arguments are series unless the parameter says otherwise
    /// (TradingView's rule), so its body is bound once, with its declared types.</summary>
    internal PineValueType BindExportedBody(PineFunctionInfo info)
    {
        var types = new List<PineValueType>();
        foreach (var p in info.Parameters)
        {
            types.Add(p.DeclaredType is { } declared
                ? (declared.Qualifier is null ? PineValueType.With(declared, PineQualifier.Series) : declared)
                : PineValueType.AnyType);
        }
        string key = string.Join("|", types.Select(TypeKey));
        if (info.Cache.TryGetValue(key, out var cached)) return cached;
        var returnType = BindUserFunctionBody(info, types);
        info.Cache[key] = returnType;
        return returnType;
    }

    private void NoteGlobalUse(PineSymbol symbol, SourceSpan span)
    {
        if (_functionDepth > 0)
        {
            if (_kind == PineScriptKind.Library) _functionGlobalUses.Add((symbol, span));
            return;
        }
        if (_currentTopStatement is not { } top) return;
        if (!_globalDeps.TryGetValue(top, out var list))
        {
            list = new List<(PineSymbol, SourceSpan)>();
            _globalDeps[top] = list;
        }
        list.Add((symbol, span));
    }

    /// <summary>What a library's functions and types read from its global scope: the function uses,
    /// and what type field defaults and parameter defaults read.</summary>
    private IEnumerable<(PineSymbol Symbol, SourceSpan Span)> LibraryRoots()
    {
        foreach (var use in _functionGlobalUses) yield return use;
        foreach (var statement in _tree.Statements)
        {
            if (statement is not (PineTypeDeclaration or PineFunctionDeclaration)) continue;
            if (_globalDeps.TryGetValue(statement, out var deps))
                foreach (var dep in deps) yield return dep;
        }
    }

    /// <summary>TradingView's rules for a library: something must be exported, an exported
    /// function types every parameter, and no function reads a global that is changed, is a
    /// collection, or comes from an input.</summary>
    private void CheckLibraryRules()
    {
        if (_kind != PineScriptKind.Library) return;
        bool exports = _allFunctions.Any(f => f.Export) ||
            _tree.Statements.Any(s => s is PineTypeDeclaration { Export: true } or PineEnumDeclaration { Export: true });
        if (!exports)
        {
            Report(PineDiagnosticCodes.LibraryRule,
                "A library needs at least one exported function or type.",
                _firstDeclarationCall?.Span ?? SourceSpan.EmptyAt(0, 1, 1));
        }
        foreach (var info in _allFunctions)
        {
            if (!info.Export) continue;
            foreach (var p in info.Parameters)
            {
                if (p.TypeRef is not null) continue;
                Report(PineDiagnosticCodes.LibraryRule,
                    $"The exported function {info.Name} must give its parameter {p.Name} a type, for example float {p.Name}.",
                    p.NameSpan);
            }
        }
        foreach (var (symbol, span) in LibraryRoots())
        {
            string? why = null;
            if (_reassignedGlobals.Contains(symbol)) why = "it is changed with :=";
            else if (symbol.Type?.Kind is PineTypeKind.Array or PineTypeKind.Matrix or PineTypeKind.Map)
                why = "it is a collection";
            else if (symbol.Type?.Qualifier == PineQualifier.Input) why = "it comes from an input";
            if (why is null) continue;
            Report(PineDiagnosticCodes.LibraryRule,
                $"A library's functions and types cannot use the global variable {symbol.Name}, because {why}.",
                span);
        }
    }

    /// <summary>The library's top-level declarations its functions and types need, in source order.</summary>
    private IReadOnlyList<PineStatement> NeededGlobals()
    {
        var needed = new HashSet<PineStatement>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<PineSymbol>(LibraryRoots().Select(r => r.Symbol));
        while (queue.TryDequeue(out var symbol))
        {
            if (symbol.DeclarationNode is not PineStatement statement || !needed.Add(statement)) continue;
            if (_globalDeps.TryGetValue(statement, out var deps))
                foreach (var dep in deps) queue.Enqueue(dep.Symbol);
        }
        return _tree.Statements.Where(needed.Contains).ToList();
    }

    private IReadOnlyList<PineBoundLibrary> CollectLibraries()
    {
        if (_modules.Count == 0) return Array.Empty<PineBoundLibrary>();
        var result = new List<PineBoundLibrary>();
        foreach (var module in _modules)
        {
            result.AddRange(module.Binder.CollectLibraries());
            result.Add(new PineBoundLibrary
            {
                Import = module.Import,
                Key = module.Key,
                Tree = module.Tree,
                NeededGlobals = module.Binder.NeededGlobals(),
            });
        }
        return result;
    }

    /// <summary>Lowering reads types, symbols and calls by node; a library's nodes are its own
    /// objects, so its binder's tables merge into the importer's without meeting.</summary>
    private void MergeLibraryBindings(PineBoundScript bound)
    {
        foreach (var module in _modules)
        {
            var binder = module.Binder;
            binder.MergeLibraryBindings(bound);
            foreach (var pair in binder._types) bound.SetType(pair.Key, pair.Value);
            foreach (var pair in binder._symbols) bound.SetSymbol(pair.Key, pair.Value);
            foreach (var pair in binder._callBindings) bound.SetCallBinding(pair.Key, pair.Value);
            foreach (var pair in binder._declarationSymbols) bound.SetDeclarationSymbols(pair.Key, pair.Value);
        }
    }
}
