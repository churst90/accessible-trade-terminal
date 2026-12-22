using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public enum PineCallBindingKind
{
    UserFunction,
    UserMethod,
    Builtin,
    BuiltinMethod,
    TypeNew,
    TypeCopy,
}

public sealed class PineCallBinding
{
    public required PineCallBindingKind Kind { get; init; }
    public PineFunctionInfo? Function { get; init; }
    public PineBuiltinFunction? Builtin { get; init; }
    public int OverloadIndex { get; init; } = -1;
    public PineExpression? Receiver { get; init; }
    public required IReadOnlyList<PineExpression?> Arguments { get; init; }
    public IReadOnlyList<PineExpression> VariadicArguments { get; init; } = Array.Empty<PineExpression>();
}
