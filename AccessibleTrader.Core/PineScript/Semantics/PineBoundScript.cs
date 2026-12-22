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

    internal PineBoundScript(
        Dictionary<PineExpression, PineValueType>? types = null,
        Dictionary<PineNode, PineSymbol>? symbols = null)
    {
        if (types is not null)
            foreach (var pair in types) _types[pair.Key] = pair.Value;
        if (symbols is not null)
            foreach (var pair in symbols) _symbols[pair.Key] = pair.Value;
    }

    public required PineSyntaxTree Tree { get; init; }
    public int Version { get; init; }
    public PineScriptKind Kind { get; init; }
    public IReadOnlyList<PineDiagnostic> Diagnostics { get; init; } = Array.Empty<PineDiagnostic>();

    public PineValueType? TypeOf(PineExpression expression) =>
        _types.TryGetValue(expression, out var type) ? type : null;

    public PineSymbol? SymbolOf(PineNode node) =>
        _symbols.TryGetValue(node, out var symbol) ? symbol : null;

    internal void SetType(PineExpression expression, PineValueType type) => _types[expression] = type;

    internal void SetSymbol(PineNode node, PineSymbol symbol) => _symbols[node] = symbol;
}

public static class PineCompiler
{
    public static PineBoundScript Check(string source)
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
        return PineBinder.Bind(tree);
    }
}
