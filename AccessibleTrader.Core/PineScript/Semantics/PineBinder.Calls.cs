using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed partial class PineBinder
{
    private static readonly HashSet<string> GlobalOnlyNames = new(StringComparer.Ordinal)
    {
        "indicator", "strategy", "library", "plot", "plotshape", "plotchar", "plotarrow",
        "plotbar", "plotcandle", "hline", "fill", "bgcolor", "barcolor", "alertcondition",
    };

    internal PineValueType BindCall(PineCallExpression call, bool valueContext)
    {
        if (call.Callee is PineNameExpression name)
            return BindNameCall(call, name, valueContext);
        if (call.Callee is PineMemberExpression member)
            return BindMemberCall(call, member, valueContext);

        var calleeType = BindExpression(call.Callee, valueContext: false);
        BindArguments(call);
        if (calleeType.Kind is PineTypeKind.Error or PineTypeKind.Any) return calleeType;
        string display = CalleeDisplayName(call.Callee);
        Report(PineDiagnosticCodes.UnknownFunction,
            $"There is no function called {display}." + PineHints.For(display, _builtins.Functions.Keys),
            call.Callee.Span);
        return PineValueType.ErrorType;
    }

    private PineValueType BindNameCall(PineCallExpression call, PineNameExpression name, bool valueContext)
    {
        var functionSymbol = LookupFunctionSymbol(name.Name);
        if (functionSymbol is not null)
        {
            SetSymbol(name, functionSymbol);
            var functionArgs = BindArguments(call);
            return BindUserFunctionCall(call, name, functionSymbol, functionSymbol.Functions, functionArgs, name.Name);
        }
        if (_builtins.FindFunction(name.Name) is { } function)
        {
            var args = BindArguments(call);
            SetSymbol(name, BuiltinFunctionSymbol(function));
            if (!function.Versions.Contains(_version))
            {
                ReportVersionOnly(name.Name, function.Versions, name.Span);
                return PineValueType.ErrorType;
            }
            return BindBuiltinCall(call, name.Name, function, receiver: null, name, args);
        }

        var symbol = LookupSymbol(name.Name);
        if (symbol is not null)
        {
            SetSymbol(name, symbol);
            switch (symbol.Kind)
            {
                case PineSymbolKind.Function:
                {
                    var args = BindArguments(call);
                    return BindUserFunctionCall(call, name, symbol, symbol.Functions, args, name.Name);
                }
                case PineSymbolKind.Variable:
                case PineSymbolKind.Parameter:
                case PineSymbolKind.LoopVariable:
                case PineSymbolKind.Field:
                case PineSymbolKind.EnumMember:
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{name.Name} is a variable, not a function.",
                        name.Span);
                    BindArguments(call);
                    return PineValueType.ErrorType;
                case PineSymbolKind.Type:
                case PineSymbolKind.Enum:
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{name.Name} is a type, not a function.",
                        name.Span);
                    BindArguments(call);
                    return PineValueType.ErrorType;
                case PineSymbolKind.Import:
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{name.Name} is the name of an imported library, not a function. Call one of its functions with a dot, for example {name.Name}.name().",
                        name.Span);
                    BindArguments(call);
                    return PineValueType.ErrorType;
            }
        }

        if (_builtins.FindValue(name.Name) is { } value)
        {
            BindArguments(call);
            if (!value.Versions.Contains(_version))
            {
                ReportVersionOnly(name.Name, value.Versions, name.Span);
                return PineValueType.ErrorType;
            }
            SetSymbol(name, BuiltinValueSymbol(value));
            Report(PineDiagnosticCodes.WrongKind,
                $"{name.Name} is a variable, not a function.",
                name.Span);
            return PineValueType.ErrorType;
        }

        if (IsKnownTypeName(name.Name))
        {
            Report(PineDiagnosticCodes.WrongKind,
                $"{name.Name} is a type, not a function.",
                name.Span);
            BindArguments(call);
            return PineValueType.ErrorType;
        }

        var below = FindDeclarationBelow(name.Name, name.Span.Start, wantFunction: true);
        if (below is not null)
        {
            Report(PineDiagnosticCodes.UnknownFunction,
                $"{name.Name} is declared below, on line {below.Value.Line}.",
                name.Span);
        }
        else
        {
            Report(PineDiagnosticCodes.UnknownFunction,
                $"There is no function called {name.Name}." +
                PineHints.For(name.Name, _builtins.Functions.Keys),
                name.Span);
        }
        BindArguments(call);
        return PineValueType.ErrorType;
    }

    private PineValueType BindMemberCall(
        PineCallExpression call, PineMemberExpression member, bool valueContext)
    {
        string? full = DottedName(member);
        if (full is not null)
        {
            string rootName = full.Split('.')[0];
            var rootSymbol = LookupSymbol(rootName);
            if (rootSymbol is not null)
            {
                switch (rootSymbol.Kind)
                {
                    case PineSymbolKind.Enum:
                        Report(PineDiagnosticCodes.WrongKind,
                            $"{full} is a variable, not a function.",
                            member.Span);
                        BindArguments(call);
                        return PineValueType.ErrorType;
                    case PineSymbolKind.Type:
                        if (member.Name == "new")
                            return BindTypeConstructor(call, member, rootSymbol);
                        if (member.Name == "copy")
                            return BindTypeCopy(call, member, rootSymbol);
                        Report(PineDiagnosticCodes.UnknownMember,
                            $"{Article(rootSymbol.Name)} {rootSymbol.Name} has no field or method called {member.Name}." +
                            PineHints.For(member.Name, new[] { "new", "copy" }),
                            member.Span);
                        BindArguments(call);
                        return PineValueType.ErrorType;
                    case PineSymbolKind.Import:
                        SetSymbol(member, rootSymbol);
                        return BindLibraryCall(call, member, full, rootSymbol);
                    case PineSymbolKind.Variable:
                    case PineSymbolKind.Parameter:
                    case PineSymbolKind.LoopVariable:
                    case PineSymbolKind.Field:
                    case PineSymbolKind.EnumMember:
                    {
                        if (_builtins.FindFunction(full) is { } namespaceFunction &&
                            ShouldUseBuiltinNamespace(full, namespaceFunction, call))
                        {
                            var namespaceArgs = BindArguments(call);
                            SetSymbol(member, BuiltinFunctionSymbol(namespaceFunction));
                            if (!namespaceFunction.Versions.Contains(_version))
                            {
                                ReportVersionOnly(full, namespaceFunction.Versions, member.Span);
                                return PineValueType.ErrorType;
                            }
                            return BindBuiltinCall(call, full, namespaceFunction, receiver: null, member, namespaceArgs);
                        }
                        var targetType = BindExpression(member.Target);
                        var args = BindArguments(call);
                        return BindMethodCall(call, member, targetType, args);
                    }
                    case PineSymbolKind.Function:
                        Report(PineDiagnosticCodes.UnknownMember,
                            $"{Article(rootSymbol.Name)} {rootSymbol.Name} has no field or method called {member.Name}." +
                            PineHints.For(member.Name, Array.Empty<string>()),
                            member.Span);
                        BindArguments(call);
                        return PineValueType.ErrorType;
                }
            }

            if (_builtins.FindValue(rootName) is not null)
            {
                var targetType = BindExpression(member.Target);
                var args = BindArguments(call);
                return BindMethodCall(call, member, targetType, args);
            }

            if (_builtins.FindFunction(full) is { } function)
            {
                var args = BindArguments(call);
                SetSymbol(member, BuiltinFunctionSymbol(function));
                if (!function.Versions.Contains(_version))
                {
                    ReportVersionOnly(full, function.Versions, member.Span);
                    return PineValueType.ErrorType;
                }
                return BindBuiltinCall(call, full, function, receiver: null, member, args);
            }

            // A method on a dotted built-in variable: line.all.size(), label.all.get(0).
            if (member.Target is PineMemberExpression && DottedName(member.Target) is { } owner
                && _builtins.FindValue(owner) is not null)
            {
                var targetType = BindExpression(member.Target);
                var args = BindArguments(call);
                return BindMethodCall(call, member, targetType, args);
            }

            if (_builtins.FindValue(full) is { } value)
            {
                BindArguments(call);
                if (!value.Versions.Contains(_version))
                {
                    ReportVersionOnly(full, value.Versions, member.Span);
                    return PineValueType.ErrorType;
                }
                SetSymbol(member, BuiltinValueSymbol(value));
                Report(PineDiagnosticCodes.WrongKind,
                    $"{full} is a variable, not a function.",
                    member.Span);
                return PineValueType.ErrorType;
            }

            if (IsKnownTypeName(full) || _builtins.FindType(full) is not null)
            {
                Report(PineDiagnosticCodes.WrongKind,
                    $"{full} is a type, not a function.",
                    member.Span);
                BindArguments(call);
                return PineValueType.ErrorType;
            }

            var below = FindDeclarationBelow(full, member.Span.Start, wantFunction: true);
            if (below is not null)
            {
                Report(PineDiagnosticCodes.UnknownFunction,
                    $"{full} is declared below, on line {below.Value.Line}.",
                    member.Span);
            }
            else
            {
                Report(PineDiagnosticCodes.UnknownFunction,
                    $"There is no function called {full}." +
                    PineHints.For(full, _builtins.Functions.Keys),
                    member.Span);
            }
            BindArguments(call);
            return PineValueType.ErrorType;
        }

        var target = BindExpression(member.Target);
        var boundArgs = BindArguments(call);
        return BindMethodCall(call, member, target, boundArgs);
    }


    private bool ShouldUseBuiltinNamespace(string full, PineBuiltinFunction function, PineCallExpression call)
    {
        int supplied = call.Arguments.Count;
        int minRequired = int.MaxValue;
        int maxParams = 0;
        bool anyVariadic = false;
        bool anyOverload = false;
        foreach (var overload in function.OverloadsFor(_version))
        {
            anyOverload = true;
            int required = 0;
            foreach (var p in overload.Parameters)
                if (!p.Optional && !p.Variadic) required++;
            if (required < minRequired) minRequired = required;
            if (overload.Parameters.Count > maxParams) maxParams = overload.Parameters.Count;
            if (overload.Parameters.Count > 0 && overload.Parameters[^1].Variadic) anyVariadic = true;
        }
        if (!anyOverload) return false;
        if (minRequired == int.MaxValue) minRequired = 0;
        bool NamespaceFits(int count) =>
            count >= minRequired && (anyVariadic || count <= maxParams);
        bool namespaceFits = NamespaceFits(supplied);
        bool methodFits = NamespaceFits(supplied + 1);
        return namespaceFits && !methodFits;
    }

    private PineValueType BindMethodCall(
        PineCallExpression call,
        PineMemberExpression member,
        PineValueType targetType,
        List<BoundArgument> args)
    {
        if (targetType.Kind is PineTypeKind.Error or PineTypeKind.Any) return targetType;
        if (targetType.Kind == PineTypeKind.Na) return PineValueType.ErrorType;

        var methods = FindVisibleMethods(member.Name, targetType);
        if (methods.Count > 0)
        {
            var receiver = MakeReceiver(member.Target, targetType);
            var allArgs = new List<BoundArgument> { receiver };
            allArgs.AddRange(args);
            return BindUserFunctionCall(call, member, methods[0].Symbol, methods, allArgs, member.Name);
        }

        if (targetType.Kind == PineTypeKind.User)
        {
            var typeSymbol = FindUserType(targetType.Name);
            var candidates = FieldCandidates(typeSymbol, targetType);
            Report(PineDiagnosticCodes.UnknownMember,
                $"{Article(targetType.Name)} {targetType.Name} has no field or method called {member.Name}." +
                PineHints.For(member.Name, candidates),
                member.Span);
            return PineValueType.ErrorType;
        }

        string? ns = MethodNamespace(targetType);
        if (ns is not null)
        {
            string fullName = ns + "." + member.Name;
            var function = _builtins.FindFunction(fullName);
            if (function is not null && function.Method)
            {
                if (!function.Versions.Contains(_version))
                {
                    ReportVersionOnly(fullName, function.Versions, member.Span);
                    return PineValueType.ErrorType;
                }
                var receiver = MakeReceiver(member.Target, targetType);
                return BindBuiltinCall(call, fullName, function, receiver, member, args);
            }
        }

        var methodCandidates = CandidateMethodNames(targetType).ToList();
        var userTypeSymbol = LookupSymbol(PineTypeWords.Name(targetType));
        if (userTypeSymbol is not null) methodCandidates.AddRange(userTypeSymbol.Fields.Select(f => f.Name));
        string typeName = PineTypeWords.Name(targetType);
        Report(PineDiagnosticCodes.UnknownMember,
            $"{Article(typeName)} {typeName} has no field or method called {member.Name}." +
            PineHints.For(member.Name, methodCandidates),
            member.Span);
        return PineValueType.ErrorType;
    }

    private List<PineFunctionInfo> FindVisibleMethods(string name, PineValueType receiverType)
    {
        var result = new List<PineFunctionInfo>();
        foreach (var symbol in _global.Functions.Values)
        {
            if (symbol.Kind != PineSymbolKind.Function) continue;
            if (symbol.DeclarationOffset > _lookupLimit) continue;
            foreach (var info in symbol.Functions)
            {
                if (!info.Method || info.Name != name) continue;
                if (info.Parameters.Count == 0) continue;
                var first = info.Parameters[0];
                if (first.DeclaredType is null) continue;
                var expected = PineValueType.With(first.DeclaredType, null);
                if (TypeFits(receiverType, expected, out _))
                    result.Add(info);
            }
        }
        AddLibraryMethods(result, name, receiverType);
        return result;
    }

    private PineValueType BindBuiltinCall(
        PineCallExpression call,
        string displayName,
        PineBuiltinFunction function,
        BoundArgument? receiver,
        PineExpression calleeNode,
        List<BoundArgument> args)
    {
        var symbol = BuiltinFunctionSymbol(function);
        SetSymbol(call, symbol);
        SetSymbol(calleeNode, symbol);

        if (_kind == PineScriptKind.Indicator &&
            function.Name.StartsWith("strategy.", StringComparison.Ordinal))
        {
            Report(PineDiagnosticCodes.StrategyOnly,
                $"{function.Name} can only be used in a strategy script.",
                call.Span);
        }

        if (function.Name.StartsWith("request.", StringComparison.Ordinal) &&
            _blockDepth > 0 &&
            !_dynamicRequests)
        {
            if (_version == 5)
            {
                Report(PineDiagnosticCodes.RequestInBlock,
                    $"In version 5, {function.Name} cannot be inside an if, for, while or switch block unless dynamic_requests is on. Move it to the top level, or turn on dynamic_requests in the declaration.",
                    call.Span);
            }
            else
            {
                Report(PineDiagnosticCodes.RequestInBlock,
                    $"{function.Name} cannot be inside an if, for, while or switch block while dynamic_requests is off. Move it to the top level, or turn on dynamic_requests in the declaration.",
                    call.Span);
            }
        }

        if (_blockDepth > 0 && GlobalOnlyNames.Contains(function.Name))
        {
            Report(PineDiagnosticCodes.GlobalOnly,
                $"{function.Name} can only be called at the top level of the script, not inside an if, for, while or switch block.",
                call.Span);
        }

        if (function.Name is "indicator" or "strategy" or "library")
        {
            if (ReferenceEquals(_firstDeclarationCall, call))
                _sawDeclaration = true;
            else if (_firstDeclarationCall is not null)
            {
                Report(PineDiagnosticCodes.SecondDeclaration,
                    $"A script can have only one declaration. The first is on line {_firstDeclarationLine}.",
                    call.Span);
            }
        }

        var allArgs = new List<BoundArgument>();
        if (receiver is not null) allArgs.Add(receiver);
        allArgs.AddRange(args);

        if (PineSpecialBuiltins.TryBind(this, call, displayName, function, allArgs, receiver, calleeNode,
                out var specialType))
            return specialType;

        var forms = new List<CallableForm>();
        foreach (var overload in function.OverloadsFor(_version))
        {
            var parameters = new List<CallableParam>();
            for (int i = 0; i < overload.Parameters.Count; i++)
                parameters.Add(ParamFromBuiltin(overload.Parameters[i], i));
            forms.Add(new CallableForm
            {
                Parameters = parameters,
                DisplayName = displayName,
                ReturnTemplate = overload.Returns,
                Payload = overload,
            });
        }
        if (forms.Count == 0)
        {
            ReportNoMatchingForm(displayName, allArgs, calleeNode);
            return PineValueType.ErrorType;
        }
        var outcomes = MatchForms(forms, allArgs, calleeNode, displayName);
        if (outcomes is null) return PineValueType.ErrorType;
        var returnType = ChooseBuiltinReturn(outcomes, allArgs, out var chosen);
        var chosenOverload = chosen.Form.Payload as PineBuiltinOverload;
        int overloadIndex = -1;
        if (chosenOverload is not null)
        {
            int index = 0;
            foreach (var overload in function.OverloadsFor(_version))
            {
                if (ReferenceEquals(overload, chosenOverload))
                {
                    overloadIndex = index;
                    break;
                }
                index++;
            }
        }
        RecordCallBinding(call,
            receiver is not null ? PineCallBindingKind.BuiltinMethod : PineCallBindingKind.Builtin,
            null, function, overloadIndex, receiver?.Expr, chosen.Form, chosen);
        return returnType;
    }

    private PineValueType BindUserFunctionCall(
        PineCallExpression call,
        PineExpression calleeNode,
        PineSymbol symbol,
        IReadOnlyList<PineFunctionInfo> infos,
        List<BoundArgument> args,
        string displayName)
    {
        var forms = new List<CallableForm>();
        foreach (var functionInfo in infos)
        {
            var parameters = new List<CallableParam>();
            for (int i = 0; i < functionInfo.Parameters.Count; i++)
                parameters.Add(ParamFromUser(functionInfo.Parameters[i], i));
            forms.Add(new CallableForm
            {
                Parameters = parameters,
                DisplayName = displayName,
                ReturnTemplate = PineValueType.AnyType,
                Payload = functionInfo,
                IsUserFunction = true,
            });
        }
        SetSymbol(calleeNode, symbol);
        SetSymbol(call, symbol);
        var outcomes = MatchForms(forms, args, calleeNode, displayName);
        if (outcomes is null) return PineValueType.ErrorType;
        var outcome = outcomes[0];
        if (outcomes.Count > 1)
        {
            int bestScore = -1;
            foreach (var candidate in outcomes)
            {
                int score = 0;
                foreach (var (arg, param, _, _) in candidate.Pairs)
                {
                    if (param.Untyped) continue;
                    if (arg.Type.Kind == param.Type.Kind) score += 2;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    outcome = candidate;
                }
            }
        }
        var info = (PineFunctionInfo)outcome.Form.Payload!;
        SetSymbol(calleeNode, info.Symbol);
        SetSymbol(call, info.Symbol);
        int userOverloadIndex = -1;
        for (int i = 0; i < infos.Count; i++)
        {
            if (ReferenceEquals(infos[i], info))
            {
                userOverloadIndex = i;
                break;
            }
        }
        RecordCallBinding(call,
            info.Method ? PineCallBindingKind.UserMethod : PineCallBindingKind.UserFunction,
            info, null, userOverloadIndex,
            info.Method ? (call.Callee as PineMemberExpression)?.Target : null,
            outcome.Form, outcome);

        if (info.Owner is { } owner && !ReferenceEquals(owner, this))
            return owner.BindExportedBody(info);

        if (_bindingStack.Contains(info))
        {
            Report(PineDiagnosticCodes.Recursion,
                $"The function {info.Name} calls itself, and Pine does not allow that.",
                calleeNode.Span);
            return PineValueType.ErrorType;
        }

        string key = string.Join("|", outcome.DerivedParamTypes.Select(TypeKey));
        if (info.Cache.TryGetValue(key, out var cached)) return cached;
        var returnType = BindUserFunctionBody(info, outcome.DerivedParamTypes);
        info.Cache[key] = returnType;
        return returnType;
    }

    private PineValueType BindUserFunctionBody(PineFunctionInfo info, IReadOnlyList<PineValueType> parameterTypes)
    {
        _bindingStack.Add(info);
        var savedScopes = _scopes.ToList();
        int savedLimit = _lookupLimit;
        int savedFunctionDepth = _functionDepth;
        int savedBlockDepth = _blockDepth;
        int savedLoopDepth = _loopDepth;
        var savedCurrentFunction = _currentFunction;
        try
        {
            _lookupLimit = info.Declaration.Span.Start;
            _functionDepth++;
            _blockDepth = 0;
            _loopDepth = 0;
            _currentFunction = info;

            _scopes.Clear();
            _scopes.Add(_global);
            var functionScope = new PineScope(_global);
            _scopes.Add(functionScope);

            var parameterSymbols = new List<PineSymbol>();
            for (int i = 0; i < info.Parameters.Count; i++)
            {
                var p = info.Parameters[i];
                var type = i < parameterTypes.Count
                    ? parameterTypes[i]
                    : (p.DeclaredType ?? PineValueType.AnyType);
                var symbol = new PineSymbol
                {
                    Name = p.Name,
                    Kind = PineSymbolKind.Parameter,
                    Type = type,
                    DeclarationSpan = p.NameSpan,
                    DeclarationNode = info.Declaration,
                    IsGlobal = false,
                };
                Declare(functionScope, p.Name, symbol, p.NameSpan);
                parameterSymbols.Add(symbol);
            }
            SetDeclarationSymbols(info.Declaration, parameterSymbols);

            var result = BindStatements(info.Body, topLevel: false, captureLastValue: true);
            return result.Type;
        }
        finally
        {
            _lookupLimit = savedLimit;
            _functionDepth = savedFunctionDepth;
            _blockDepth = savedBlockDepth;
            _loopDepth = savedLoopDepth;
            _currentFunction = savedCurrentFunction;
            _scopes.Clear();
            _scopes.AddRange(savedScopes);
            _bindingStack.RemoveAt(_bindingStack.Count - 1);
        }
    }

    private PineValueType BindTypeConstructor(
        PineCallExpression call, PineMemberExpression member, PineSymbol typeSymbol)
    {
        var args = BindArguments(call);
        var parameters = new List<CallableParam>();
        for (int i = 0; i < typeSymbol.Fields.Count; i++)
        {
            var field = typeSymbol.Fields[i];
            parameters.Add(new CallableParam
            {
                Name = field.Name,
                Type = field.Type,
                Optional = true,
                Index = i,
            });
        }
        string displayName = typeSymbol.Name + ".new";
        var form = new CallableForm
        {
            Parameters = parameters,
            DisplayName = displayName,
            ReturnTemplate = PineValueType.User(typeSymbol.UserTypeName ?? typeSymbol.Name, PineQualifier.Series),
            Payload = typeSymbol,
        };
        SetSymbol(member, typeSymbol);
        SetSymbol(call, typeSymbol);
        if (member.Target is PineNameExpression targetName) SetSymbol(targetName, typeSymbol);
        var outcomes = MatchForms(new[] { form }, args, member, displayName);
        if (outcomes is null) return PineValueType.ErrorType;
        RecordCallBinding(call, PineCallBindingKind.TypeNew, null, null, -1, null, form, outcomes[0]);
        return PineValueType.User(typeSymbol.UserTypeName ?? typeSymbol.Name, PineQualifier.Series);
    }

    private PineValueType BindTypeCopy(
        PineCallExpression call, PineMemberExpression member, PineSymbol typeSymbol)
    {
        var args = BindArguments(call);
        string displayName = typeSymbol.Name + ".copy";
        var form = new CallableForm
        {
            Parameters = new[]
            {
                new CallableParam
                {
                    Name = "x",
                    Type = PineValueType.User(typeSymbol.UserTypeName ?? typeSymbol.Name, null),
                    Index = 0,
                },
            },
            DisplayName = displayName,
            ReturnTemplate = PineValueType.User(typeSymbol.UserTypeName ?? typeSymbol.Name, PineQualifier.Series),
            Payload = typeSymbol,
        };
        SetSymbol(member, typeSymbol);
        SetSymbol(call, typeSymbol);
        if (member.Target is PineNameExpression targetName) SetSymbol(targetName, typeSymbol);
        var outcomes = MatchForms(new[] { form }, args, member, displayName);
        if (outcomes is null) return PineValueType.ErrorType;
        RecordCallBinding(call, PineCallBindingKind.TypeCopy, null, null, -1, null, form, outcomes[0]);
        return PineValueType.User(typeSymbol.UserTypeName ?? typeSymbol.Name, PineQualifier.Series);
    }

    internal PineSymbol BuiltinValueSymbol(PineBuiltinValue value) => new()
    {
        Name = value.Name,
        Kind = value.Type.Qualifier == PineQualifier.Const
            ? PineSymbolKind.BuiltinConstant
            : PineSymbolKind.BuiltinVariable,
        Type = value.Type,
        IsBuiltin = true,
        IsReadOnly = true,
        BuiltinValue = value,
        Versions = value.Versions,
    };

    internal PineSymbol BuiltinFunctionSymbol(PineBuiltinFunction function) => new()
    {
        Name = function.Name,
        Kind = PineSymbolKind.BuiltinFunction,
        IsBuiltin = true,
        IsReadOnly = true,
        BuiltinFunction = function,
        Versions = function.Versions,
    };

    internal void ReportVersionOnly(string name, IReadOnlyList<int> versions, SourceSpan span)
    {
        int other = versions.Count > 0 ? versions[0] : (_version == 5 ? 6 : 5);
        Report(PineDiagnosticCodes.VersionOnly,
            $"{name} exists only in Pine Script version {other}.",
            span);
    }
}
