using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed partial class PineBinder
{
    private void BindFunctionDeclaration(PineFunctionDeclaration func, bool topLevel)
    {
        if (!topLevel || _functionDepth > 0)
        {
            Report(PineDiagnosticCodes.FunctionNotGlobal,
                "Functions can only be declared at the top level of the script, not inside a block.",
                func.Span);
            return;
        }
        if (func.Export && _kind != PineScriptKind.Library)
        {
            Report(PineDiagnosticCodes.ExportOutsideLibrary,
                "Only a library can export, and this script is not a library.",
                func.Span);
        }

        var parameters = new List<PineParameterInfo>();
        var seenParams = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in func.Parameters)
        {
            if (!seenParams.Add(p.Name))
            {
                Report(PineDiagnosticCodes.AlreadyDeclared,
                    $"This function already has a parameter called {p.Name}.",
                    p.NameSpan);
            }
            PineValueType? declared = null;
            if (p.Type is not null)
            {
                var resolved = ResolveTypeRef(p.Type);
                if (resolved.Kind != PineTypeKind.Error) declared = resolved;
            }
            var info = new PineParameterInfo
            {
                Name = p.Name,
                TypeRef = p.Type,
                DeclaredType = declared,
                Default = p.Default,
                NameSpan = p.NameSpan,
            };
            if (p.Default is not null)
            {
                var defaultType = BindExpression(p.Default);
                info.DefaultType = defaultType;
            }
            parameters.Add(info);
        }

        var existing = CurrentScope.Functions.TryGetValue(func.Name, out var existingSymbol)
            ? existingSymbol
            : null;
        if (existing is not null && existing.Kind != PineSymbolKind.Function)
        {
            Report(PineDiagnosticCodes.AlreadyDeclared,
                $"{func.Name} is already declared on line {existing.DeclarationSpan.Line}. To change its value, use the colon-equals sign (:=).",
                func.NameSpan);
            return;
        }

        PineSymbol symbol;
        if (existing is not null)
        {
            string key = ParameterSignature(parameters);
            if (existing.Functions.Any(f => ParameterSignature(f.Parameters) == key))
            {
                Report(PineDiagnosticCodes.AlreadyDeclared,
                    $"{func.Name} is already declared on line {existing.DeclarationSpan.Line}. To change its value, use the colon-equals sign (:=).",
                    func.NameSpan);
                return;
            }
            symbol = existing;
        }
        else
        {
            symbol = new PineSymbol
            {
                Name = func.Name,
                Kind = PineSymbolKind.Function,
                DeclarationSpan = func.Span,
                DeclarationNode = func,
                IsGlobal = true,
            };
            CurrentScope.Functions[func.Name] = symbol;
        }

        var functionInfo = new PineFunctionInfo
        {
            Name = func.Name,
            Method = func.Method,
            Export = func.Export,
            Declaration = func,
            Parameters = parameters,
            Body = func.Body,
            Symbol = symbol,
            Owner = this,
        };
        symbol.Functions.Add(functionInfo);
        _allFunctions.Add(functionInfo);
        SetSymbol(func, symbol);
    }

    private static string ParameterSignature(IReadOnlyList<PineParameterInfo> parameters)
    {
        var parts = new List<string>();
        foreach (var p in parameters)
        {
            if (p.TypeRef is null) parts.Add("?");
            else parts.Add(TypeKey(p.DeclaredType));
        }
        return string.Join(",", parts);
    }

    private static string TypeKey(PineValueType? type)
    {
        if (type is null) return "?";
        string qualifier = type.Qualifier?.ToString() ?? "";
        return qualifier + ":" + type.Kind + ":" + type.Name + ":" +
               string.Join(",", type.Arguments.Select(TypeKey));
    }

    private void BindTypeDeclaration(PineTypeDeclaration typeDecl, bool topLevel)
    {
        if (!topLevel || _functionDepth > 0)
        {
            Report(PineDiagnosticCodes.FunctionNotGlobal,
                "Functions can only be declared at the top level of the script, not inside a block.",
                typeDecl.Span);
            return;
        }
        if (typeDecl.Export && _kind != PineScriptKind.Library)
        {
            Report(PineDiagnosticCodes.ExportOutsideLibrary,
                "Only a library can export, and this script is not a library.",
                typeDecl.Span);
        }

        var fields = new List<PineFieldInfo>();
        var seenFields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in typeDecl.Fields)
        {
            var fieldType = ResolveTypeRef(f.Type);
            PineExpression? defaultExpr = null;
            bool hasDefault = f.Default is not null;
            if (f.Default is not null)
            {
                defaultExpr = f.Default;
                var defaultType = BindExpression(f.Default);
                if (fieldType.Kind != PineTypeKind.Error &&
                    defaultType.Kind is not (PineTypeKind.Error or PineTypeKind.Any) &&
                    !TypeFits(defaultType, fieldType, out _))
                {
                    Report(PineDiagnosticCodes.ValueType,
                        $"{f.Name} holds {PineTypeWords.Describe(fieldType)}, so it cannot be given {PineTypeWords.Describe(defaultType)}.",
                        f.Default.Span);
                }
            }
            if (!seenFields.Add(f.Name))
            {
                var first = fields.First(x => x.Name == f.Name);
                Report(PineDiagnosticCodes.AlreadyDeclared,
                    $"{f.Name} is already declared on line {first.NameSpan.Line}. To change its value, use the colon-equals sign (:=).",
                    f.NameSpan);
                continue;
            }
            if (fieldType.Kind != PineTypeKind.Error && fieldType.Qualifier is null)
                fieldType = PineValueType.With(fieldType, PineQualifier.Series);
            var fieldInfo = new PineFieldInfo
            {
                Name = f.Name,
                TypeRef = f.Type,
                Type = fieldType,
                HasDefault = hasDefault,
                Varip = f.Varip,
                Default = defaultExpr,
                NameSpan = f.NameSpan,
            };
            var fieldSymbol = new PineSymbol
            {
                Name = f.Name,
                Kind = PineSymbolKind.Field,
                Type = fieldType,
                DeclarationSpan = f.NameSpan,
                DeclarationNode = f,
                UserTypeName = _typePrefix + typeDecl.Name,
            };
            fieldInfo.Symbol = fieldSymbol;
            SetSymbol(f, fieldSymbol);
            fields.Add(fieldInfo);
        }

        var symbol = new PineSymbol
        {
            Name = typeDecl.Name,
            Kind = PineSymbolKind.Type,
            Type = PineValueType.User(_typePrefix + typeDecl.Name, PineQualifier.Series),
            DeclarationSpan = typeDecl.Span,
            DeclarationNode = typeDecl,
            IsGlobal = true,
            UserTypeName = _typePrefix + typeDecl.Name,
        };
        symbol.Fields.AddRange(fields);
        _userTypes.TryAdd(symbol.UserTypeName, symbol);
        var declared = Declare(CurrentScope, typeDecl.Name, symbol, typeDecl.NameSpan);
        SetSymbol(typeDecl, declared);
    }

    private void BindEnumDeclaration(PineEnumDeclaration enumDecl, bool topLevel)
    {
        if (!topLevel || _functionDepth > 0)
        {
            Report(PineDiagnosticCodes.FunctionNotGlobal,
                "Functions can only be declared at the top level of the script, not inside a block.",
                enumDecl.Span);
            return;
        }
        if (enumDecl.Export && _kind != PineScriptKind.Library)
        {
            Report(PineDiagnosticCodes.ExportOutsideLibrary,
                "Only a library can export, and this script is not a library.",
                enumDecl.Span);
        }

        var symbol = new PineSymbol
        {
            Name = enumDecl.Name,
            Kind = PineSymbolKind.Enum,
            Type = PineValueType.Enum(_typePrefix + enumDecl.Name, PineQualifier.Const),
            DeclarationSpan = enumDecl.Span,
            DeclarationNode = enumDecl,
            IsGlobal = true,
            EnumName = _typePrefix + enumDecl.Name,
        };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in enumDecl.Members)
        {
            if (m.Value is not null) BindExpression(m.Value);
            if (!seen.Add(m.Name))
            {
                var first = symbol.Members.First(x => x.Name == m.Name);
                Report(PineDiagnosticCodes.AlreadyDeclared,
                    $"{m.Name} is already declared on line {first.NameSpan.Line}. To change its value, use the colon-equals sign (:=).",
                    m.NameSpan);
                continue;
            }
            var memberInfo = new PineEnumMemberInfo
            {
                Name = m.Name,
                Owner = enumDecl,
                NameSpan = m.NameSpan,
            };
            var memberSymbol = new PineSymbol
            {
                Name = m.Name,
                Kind = PineSymbolKind.EnumMember,
                Type = PineValueType.Enum(_typePrefix + enumDecl.Name, PineQualifier.Const),
                DeclarationSpan = m.NameSpan,
                DeclarationNode = m,
                EnumName = _typePrefix + enumDecl.Name,
            };
            memberInfo.Symbol = memberSymbol;
            symbol.Members.Add(memberInfo);
            SetSymbol(m, memberSymbol);
        }
        var declared = Declare(CurrentScope, enumDecl.Name, symbol, enumDecl.NameSpan);
        SetSymbol(enumDecl, declared);
    }

    private void BindImport(PineImportStatement import)
    {
        string alias = import.Alias ?? import.Library;
        var symbol = new PineSymbol
        {
            Name = alias,
            Kind = PineSymbolKind.Import,
            Type = PineValueType.AnyType,
            DeclarationSpan = import.Span,
            DeclarationNode = import,
            IsGlobal = CurrentScope == _global,
            Library = LoadLibrary(import, alias),
        };
        var declared = Declare(CurrentScope, alias, symbol, import.Span);
        SetSymbol(import, declared);
    }

    private void BindUncalledFunctions()
    {
        foreach (var info in _allFunctions)
        {
            if (info.Cache.Count > 0) continue;
            if (info.Binding.Count > 0) continue;
            var parameterTypes = new List<PineValueType>();
            foreach (var p in info.Parameters)
            {
                parameterTypes.Add(p.DeclaredType is { } dt
                    ? (dt.Qualifier is null ? PineValueType.With(dt, PineQualifier.Series) : dt)
                    : PineValueType.AnyType);
            }
            BindUserFunctionBody(info, parameterTypes);
        }
    }
}
