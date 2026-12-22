namespace AccessibleTrader.Core.PineScript.Syntax;

/// <summary>
/// A position in the source text. Offsets are 0-based UTF-16 code units; lines and
/// columns are 1-based. A tab counts as one column. <see cref="EndLine"/> and
/// <see cref="EndColumn"/> give the position of the last character covered by the
/// span (or of the start position when <see cref="Length"/> is zero).
/// </summary>
public readonly record struct SourceSpan(
    int Start,
    int Length,
    int Line,
    int Column,
    int EndLine,
    int EndColumn)
{
    public int End => Start + Length;

    public static SourceSpan EmptyAt(int offset, int line, int column) =>
        new(offset, 0, line, column, line, column);

    public static SourceSpan Combine(SourceSpan first, SourceSpan last)
    {
        if (last.Start + last.Length < first.Start) return first;
        int start = first.Start;
        int end = last.Start + last.Length;
        int endLine = last.Length == 0 ? last.Line : last.EndLine;
        int endColumn = last.Length == 0 ? last.Column : last.EndColumn;
        return new SourceSpan(start, end - start, first.Line, first.Column, endLine, endColumn);
    }
}
