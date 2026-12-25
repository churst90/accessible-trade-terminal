using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public enum PineScriptKind
{
    None,
    Indicator,
    Strategy,
    Library,
}

public sealed class PineBoundScript
{
    private readonly Dictionary<PineExpression, PineValueType> _types =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineNode, PineSymbol> _symbols =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineCallExpression, PineCallBinding> _callBindings =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PineNode, IReadOnlyList<PineSymbol>> _declarationSymbols =
        new(ReferenceEqualityComparer.Instance);

    internal PineBoundScript(
        Dictionary<PineExpression, PineValueType>? types = null,
        Dictionary<PineNode, PineSymbol>? symbols = null,
        Dictionary<PineCallExpression, PineCallBinding>? callBindings = null,
        Dictionary<PineNode, IReadOnlyList<PineSymbol>>? declarationSymbols = null)
    {
        if (types is not null)
            foreach (var pair in types) _types[pair.Key] = pair.Value;
        if (symbols is not null)
            foreach (var pair in symbols) _symbols[pair.Key] = pair.Value;
        if (callBindings is not null)
            foreach (var pair in callBindings) _callBindings[pair.Key] = pair.Value;
        if (declarationSymbols is not null)
            foreach (var pair in declarationSymbols) _declarationSymbols[pair.Key] = pair.Value;
    }

    public required PineSyntaxTree Tree { get; init; }
    public int Version { get; init; }
    public PineScriptKind Kind { get; init; }
    public IReadOnlyList<PineDiagnostic> Diagnostics { get; init; } = Array.Empty<PineDiagnostic>();
    /// <summary>Every library the script imports, directly or through another library, inner ones first.</summary>
    public IReadOnlyList<PineBoundLibrary> Libraries { get; init; } = Array.Empty<PineBoundLibrary>();

    public PineBoundLibrary? LibraryFor(PineImportStatement import)
    {
        foreach (var library in Libraries)
            if (ReferenceEquals(library.Import, import)) return library;
        return null;
    }

    public PineValueType? TypeOf(PineExpression expression) =>
        _types.TryGetValue(expression, out var type) ? type : null;

    public PineSymbol? SymbolOf(PineNode node) =>
        _symbols.TryGetValue(node, out var symbol) ? symbol : null;

    public PineCallBinding? CallOf(PineCallExpression call) =>
        _callBindings.TryGetValue(call, out var binding) ? binding : null;

    public IReadOnlyList<PineSymbol> DeclarationSymbolsOf(PineNode node)
    {
        if (_declarationSymbols.TryGetValue(node, out var symbols)) return symbols;
        var symbol = SymbolOf(node);
        return symbol is null ? Array.Empty<PineSymbol>() : new[] { symbol };
    }

    internal void SetType(PineExpression expression, PineValueType type) => _types[expression] = type;

    internal void SetSymbol(PineNode node, PineSymbol symbol) => _symbols[node] = symbol;

    internal void SetCallBinding(PineCallExpression call, PineCallBinding binding) =>
        _callBindings[call] = binding;

    internal void SetDeclarationSymbols(PineNode node, IReadOnlyList<PineSymbol> symbols) =>
        _declarationSymbols[node] = symbols;
}

public static class PineCompiler
{
    public static PineBoundScript Check(string source) => Check(source, null);

    /// <summary>Checks a script whose imports are looked up in <paramref name="libraries"/>.</summary>
    public static PineBoundScript Check(string source, IPineLibrarySource? libraries)
    {
        var tree = PineParser.Parse(source ?? string.Empty);
        if (tree.Diagnostics.Count > 0)
        {
            return new PineBoundScript
            {
                Tree = tree,
                Version = tree.Version ?? 5,
                Kind = PineScriptKind.None,
                Diagnostics = Array.Empty<PineDiagnostic>(),
            };
        }
        return PineBinder.Bind(tree, libraries);
    }
}
