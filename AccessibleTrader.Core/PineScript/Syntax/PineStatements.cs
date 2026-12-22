namespace AccessibleTrader.Core.PineScript.Syntax;

public enum PineDeclarationMode
{
    None,
    Var,
    Varip,
}

public sealed record PineVariableDeclaration(
    SourceSpan Span,
    PineDeclarationMode Mode,
    PineTypeRef? Type,
    string Name,
    PineExpression Value) : PineStatement(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineTupleDeclaration(
    SourceSpan Span,
    IReadOnlyList<string> Names,
    PineExpression Value) : PineStatement(Span)
{
    public IReadOnlyList<SourceSpan> NameSpans { get; init; } = Array.Empty<SourceSpan>();
}

public sealed record PineReassignment(
    SourceSpan Span,
    PineExpression Target,
    PineExpression Value) : PineStatement(Span);

public sealed record PineCompoundAssignment(
    SourceSpan Span,
    string Operator,
    PineExpression Target,
    PineExpression Value) : PineStatement(Span);

public sealed record PineExpressionStatement(
    SourceSpan Span,
    PineExpression Expression) : PineStatement(Span);

public sealed record PineBlockStatement(
    SourceSpan Span,
    IReadOnlyList<PineStatement> Statements) : PineStatement(Span);

public sealed record PineParameter(
    SourceSpan Span,
    PineTypeRef? Type,
    string Name,
    PineExpression? Default) : PineNode(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineFunctionDeclaration(
    SourceSpan Span,
    bool Export,
    bool Method,
    string Name,
    IReadOnlyList<PineParameter> Parameters,
    PineStatement Body) : PineStatement(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineField(
    SourceSpan Span,
    bool Varip,
    PineTypeRef Type,
    string Name,
    PineExpression? Default) : PineNode(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineTypeDeclaration(
    SourceSpan Span,
    bool Export,
    string Name,
    IReadOnlyList<PineField> Fields) : PineStatement(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineEnumMember(
    SourceSpan Span,
    string Name,
    PineExpression? Value) : PineNode(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineEnumDeclaration(
    SourceSpan Span,
    bool Export,
    string Name,
    IReadOnlyList<PineEnumMember> Members) : PineStatement(Span)
{
    public SourceSpan NameSpan { get; init; }
}

public sealed record PineImportStatement(
    SourceSpan Span,
    string User,
    string Library,
    int Version,
    string? Alias) : PineStatement(Span);

public sealed record PineBreakStatement(SourceSpan Span) : PineStatement(Span);

public sealed record PineContinueStatement(SourceSpan Span) : PineStatement(Span);
