namespace AccessibleTrader.Core.PineScript.Syntax;

public enum PineLiteralKind
{
    Int,
    Float,
    String,
    Bool,
    Colour,
}

public sealed record PineNameExpression(SourceSpan Span, string Name) : PineExpression(Span);

public sealed record PineLiteralExpression(
    SourceSpan Span,
    PineLiteralKind Kind,
    string RawText,
    object? Value) : PineExpression(Span);

public sealed record PineMemberExpression(
    SourceSpan Span,
    PineExpression Target,
    string Name) : PineExpression(Span);

public sealed record PineCallArgument(
    SourceSpan Span,
    string? Name,
    PineExpression Value) : PineNode(Span);

public sealed record PineCallExpression(
    SourceSpan Span,
    PineExpression Callee,
    IReadOnlyList<PineTypeRef> TypeArguments,
    IReadOnlyList<PineCallArgument> Arguments) : PineExpression(Span)
{
    public PineCallExpression(SourceSpan span, PineExpression callee, IReadOnlyList<PineCallArgument> arguments)
        : this(span, callee, Array.Empty<PineTypeRef>(), arguments)
    {
    }
}

public sealed record PineHistoryExpression(
    SourceSpan Span,
    PineExpression Target,
    PineExpression Index) : PineExpression(Span);

public sealed record PineUnaryExpression(
    SourceSpan Span,
    string Operator,
    PineExpression Operand) : PineExpression(Span);

public sealed record PineBinaryExpression(
    SourceSpan Span,
    string Operator,
    PineExpression Left,
    PineExpression Right) : PineExpression(Span);

public sealed record PineTernaryExpression(
    SourceSpan Span,
    PineExpression Condition,
    PineExpression WhenTrue,
    PineExpression WhenFalse) : PineExpression(Span);

public sealed record PineTupleExpression(
    SourceSpan Span,
    IReadOnlyList<PineExpression> Items) : PineExpression(Span);

public sealed record PineElseIfClause(
    SourceSpan Span,
    PineExpression Condition,
    PineStatement Body) : PineNode(Span);

public sealed record PineIfExpression(
    SourceSpan Span,
    PineExpression Condition,
    PineStatement Then,
    IReadOnlyList<PineElseIfClause> ElseIfs,
    PineStatement? Else) : PineExpression(Span);

public sealed record PineSwitchCase(
    SourceSpan Span,
    PineExpression? Pattern,
    PineStatement Body) : PineNode(Span);

public sealed record PineSwitchExpression(
    SourceSpan Span,
    PineExpression? Subject,
    IReadOnlyList<PineSwitchCase> Cases,
    PineSwitchCase? Default) : PineExpression(Span);

public sealed record PineForToExpression(
    SourceSpan Span,
    string Iterator,
    PineExpression From,
    PineExpression To,
    PineExpression? By,
    PineStatement Body) : PineExpression(Span);

public sealed record PineForInExpression(
    SourceSpan Span,
    IReadOnlyList<string> Variables,
    PineExpression Collection,
    PineStatement Body) : PineExpression(Span);

public sealed record PineWhileExpression(
    SourceSpan Span,
    PineExpression Condition,
    PineStatement Body) : PineExpression(Span);
