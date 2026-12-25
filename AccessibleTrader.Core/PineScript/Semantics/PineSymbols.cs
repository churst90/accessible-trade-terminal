using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public enum PineSymbolKind
{
    Variable,
    Parameter,
    LoopVariable,
    Function,
    Type,
    Enum,
    EnumMember,
    Field,
    Import,
    BuiltinVariable,
    BuiltinConstant,
    BuiltinFunction,
    BuiltinType,
}

public sealed class PineParameterInfo
{
    public required string Name { get; init; }
    public PineTypeRef? TypeRef { get; init; }
    public PineValueType? DeclaredType { get; init; }
    public PineExpression? Default { get; init; }
    public PineValueType? DefaultType { get; set; }
    public SourceSpan NameSpan { get; init; }
    public bool HasDefault => Default is not null;
}

public sealed class PineFunctionInfo
{
    public required string Name { get; init; }
    public required bool Method { get; init; }
    public required bool Export { get; init; }
    public required PineFunctionDeclaration Declaration { get; init; }
    public required IReadOnlyList<PineParameterInfo> Parameters { get; init; }
    public required PineStatement Body { get; init; }
    public required PineSymbol Symbol { get; init; }
    public Dictionary<string, PineValueType> Cache { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Binding { get; } = new(StringComparer.Ordinal);
    /// <summary>The binder of the script that declares this function; a library's function is
    /// bound by the library's own binder, with the library's names in sight.</summary>
    internal PineBinder? Owner { get; init; }
}

public sealed class PineFieldInfo
{
    public required string Name { get; init; }
    public required PineTypeRef TypeRef { get; init; }
    public required PineValueType Type { get; init; }
    public required bool HasDefault { get; init; }
    public bool Varip { get; init; }
    public PineExpression? Default { get; init; }
    public SourceSpan NameSpan { get; init; }
    public PineSymbol? Symbol { get; set; }
}

public sealed class PineEnumMemberInfo
{
    public required string Name { get; init; }
    public required PineEnumDeclaration Owner { get; init; }
    public SourceSpan NameSpan { get; init; }
    public PineSymbol? Symbol { get; set; }
}

public sealed class PineSymbol
{
    public required string Name { get; init; }
    public required PineSymbolKind Kind { get; init; }
    public PineValueType? Type { get; set; }
    public SourceSpan DeclarationSpan { get; init; }
    public PineNode? DeclarationNode { get; init; }
    public bool IsBuiltin { get; init; }
    public bool IsReadOnly { get; init; }
    public bool IsGlobal { get; init; }
    public int DeclarationOffset => DeclarationSpan.Start;

    public PineBuiltinFunction? BuiltinFunction { get; init; }
    public PineBuiltinValue? BuiltinValue { get; init; }
    public string? BuiltinTypeName { get; init; }
    public IReadOnlyList<int> Versions { get; init; } = Array.Empty<int>();

    public List<PineFunctionInfo> Functions { get; } = new();
    public List<PineFieldInfo> Fields { get; } = new();
    public List<PineEnumMemberInfo> Members { get; } = new();
    public string? UserTypeName { get; set; }
    public string? EnumName { get; set; }
    /// <summary>For an import: the library it names, or null when that library could not be loaded
    /// (the import already has its diagnostic).</summary>
    internal PineLibraryModule? Library { get; init; }

    public PineFunctionInfo? PrimaryFunction => Functions.Count > 0 ? Functions[0] : null;
}

internal sealed class PineScope
{
    public PineScope(PineScope? parent)
    {
        Parent = parent;
    }

    public PineScope? Parent { get; }
    public Dictionary<string, PineSymbol> Symbols { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, PineSymbol> Functions { get; } = new(StringComparer.Ordinal);
}
