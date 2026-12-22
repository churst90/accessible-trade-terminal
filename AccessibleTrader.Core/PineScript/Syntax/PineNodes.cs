namespace AccessibleTrader.Core.PineScript.Syntax;

public abstract record PineNode(SourceSpan Span);

public abstract record PineStatement(SourceSpan Span) : PineNode(Span);

public abstract record PineExpression(SourceSpan Span) : PineNode(Span);

public sealed record PineTypeRef(
    SourceSpan Span,
    string? Qualifier,
    string Name,
    IReadOnlyList<PineTypeRef> TypeArguments,
    bool ArraySuffix) : PineNode(Span)
{
    public PineTypeRef(SourceSpan span, string? qualifier, string name, bool arraySuffix)
        : this(span, qualifier, name, Array.Empty<PineTypeRef>(), arraySuffix)
    {
    }
}
