namespace AccessibleTrader.Core.PineScript.Syntax;

public sealed record PineSyntaxTree(
    string Source,
    IReadOnlyList<PineStatement> Statements,
    int? Version,
    IReadOnlyList<PineAnnotation> Annotations,
    IReadOnlyList<PineComment> Comments,
    IReadOnlyList<PineDiagnostic> Diagnostics);
