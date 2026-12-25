namespace AccessibleTrader.Core.PineScript.Syntax;

internal static class PineLexerLines
{
    private static bool IsContinuationOperator(PineTokenKind kind) => kind is
        PineTokenKind.And or PineTokenKind.Or or PineTokenKind.Colon or PineTokenKind.Reassign or
        PineTokenKind.Comma or PineTokenKind.Equal or PineTokenKind.Assign or PineTokenKind.Greater or
        PineTokenKind.GreaterEqual or PineTokenKind.Less or PineTokenKind.LessEqual or
        PineTokenKind.MinusEqual or PineTokenKind.Minus or PineTokenKind.NotEqual or
        PineTokenKind.Percent or PineTokenKind.PercentEqual or PineTokenKind.Plus or
        PineTokenKind.PlusEqual or PineTokenKind.Question or PineTokenKind.Slash or
        PineTokenKind.SlashEqual or PineTokenKind.Star or PineTokenKind.StarEqual;

    private static bool IsContinuationPrefix(PineToken token) =>
        IsContinuationOperator(token.Kind) || token.Kind is PineTokenKind.LParen or PineTokenKind.LBracket;

    private static bool IsStatementKeyword(PineTokenKind kind) => kind is
        PineTokenKind.If or PineTokenKind.Else or PineTokenKind.Switch or PineTokenKind.For or
        PineTokenKind.While or PineTokenKind.Break or PineTokenKind.Continue or
        PineTokenKind.Import or PineTokenKind.Export or PineTokenKind.Var or PineTokenKind.Varip;

    private static int IndentWidth(string source, int offset)
    {
        int start = offset;
        while (start > 0)
        {
            char p = source[start - 1];
            if (p != ' ' && p != '\t' && p != '\f') break;
            start--;
        }
        int width = 0;
        for (int i = start; i < offset; i++)
        {
            char c = source[i];
            if (c == ' ') width++;
            else if (c == '\t') width += 4;
            else if (c == '\f') width = 0;
        }
        return width;
    }

    private static bool LineStartsNewStatement(List<PineToken> raw, int startIndex)
    {
        var first = raw[startIndex];
        // No statement begins with a closing bracket: `) =>` on its own line (TradingView's
        // style for a long function header) closes the header, it does not start a line.
        if (first.Kind is PineTokenKind.RParen or PineTokenKind.RBracket) return false;
        if (IsStatementKeyword(first.Kind)) return true;
        if (first.Kind == PineTokenKind.Name &&
            (first.Text == "type" || first.Text == "enum") &&
            startIndex + 1 < raw.Count && raw[startIndex + 1].Kind == PineTokenKind.Name)
            return true;

        int depth = 0;
        for (int k = startIndex; k < raw.Count; k++)
        {
            var tk = raw[k];
            if (tk.Kind == PineTokenKind.Newline) break;
            if (tk.Kind == PineTokenKind.LParen || tk.Kind == PineTokenKind.LBracket) depth++;
            else if (tk.Kind == PineTokenKind.RParen || tk.Kind == PineTokenKind.RBracket)
            {
                if (depth > 0) depth--;
            }
            else if (depth == 0)
            {
                if (tk.Kind is PineTokenKind.Assign or PineTokenKind.Reassign or
                    PineTokenKind.PlusEqual or PineTokenKind.MinusEqual or
                    PineTokenKind.StarEqual or PineTokenKind.SlashEqual or
                    PineTokenKind.PercentEqual)
                    return true;
                if (tk.Kind == PineTokenKind.Arrow) return true;
            }
            if (k == startIndex + 1 && first.Kind == PineTokenKind.Name &&
                tk.Kind == PineTokenKind.LParen)
                return true;
        }
        return false;
    }

    // A line ending in an operator normally continues on the next line. When the next line is at block
    // indentation and is a statement of its own (`entryLong =` then `x = 1`), the operator is missing
    // its value: end the line there, so the problem is reported on the line that has it instead of as
    // "extra text" on the next one. A trailing comma still joins (`a = 1,` then `b = 2`).
    private static bool OperatorLineEndsBeforeStatement(
        PineToken last, int width, int blockWidth, List<PineToken> raw, int nextIndex) =>
        last.Kind != PineTokenKind.Comma && width % 4 == 0 && width <= blockWidth &&
        LineStartsNewStatement(raw, nextIndex);

    private static (int Line, int Col) EndPosition(string source)
    {
        int line = 1, col = 1;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '\r')
            {
                if (i + 1 < source.Length && source[i + 1] == '\n') i++;
                line++;
                col = 1;
            }
            else if (c == '\n')
            {
                line++;
                col = 1;
            }
            else
            {
                col++;
            }
        }
        return (line, col);
    }

    private static void AddDiag(List<PineDiagnostic> diags, HashSet<int> lines,
        string code, string message, SourceSpan span)
    {
        if (!lines.Add(span.Line)) return;
        diags.Add(new PineDiagnostic(code, message, span));
    }

    public static (List<PineToken> Tokens, List<PineDiagnostic> Diagnostics) Apply(
        List<PineToken> raw, string source, List<PineDiagnostic> initialDiagnostics)
    {
        var output = new List<PineToken>();
        var diagnostics = new List<PineDiagnostic>(initialDiagnostics);
        var diagnosticLines = new HashSet<int>();
        foreach (var d in diagnostics) diagnosticLines.Add(d.Span.Line);
        var indents = new List<int> { 0 };
        bool hasContent = false;
        int depth = 0;
        PineToken? lastSignificant = null;
        int i = 0;

        while (i < raw.Count)
        {
            var tok = raw[i];
            if (tok.Kind == PineTokenKind.Newline)
            {
                var firstNl = tok;
                int j = i;
                while (j < raw.Count && raw[j].Kind == PineTokenKind.Newline) j++;
                PineToken? next = j < raw.Count ? raw[j] : null;

                if (depth > 0)
                {
                    bool boundary = next is not null &&
                        lastSignificant is not null &&
                        !IsContinuationPrefix(lastSignificant) &&
                        IndentWidth(source, next.Span.Start) <= indents[^1] &&
                        IndentWidth(source, next.Span.Start) % 4 == 0 &&
                        LineStartsNewStatement(raw, j);
                    if (!boundary)
                    {
                        i = j;
                        continue;
                    }
                    depth = 0;
                }

                i = j;
                if (next is null)
                {
                    if (hasContent && output.Count > 0 && output[^1].Kind != PineTokenKind.Newline)
                        output.Add(MakeNewline(firstNl));
                    continue;
                }
                if (!hasContent)
                {
                    continue;
                }
                int width = IndentWidth(source, next.Span.Start);
                if (lastSignificant is not null && IsContinuationOperator(lastSignificant.Kind) &&
                    !OperatorLineEndsBeforeStatement(lastSignificant, width, indents[^1], raw, j))
                {
                    continue;
                }
                if (width % 4 != 0)
                {
                    continue;
                }

                output.Add(MakeNewline(firstNl));
                int top = indents[^1];
                if (width > top)
                {
                    indents.Add(width);
                    output.Add(MakeSynthetic(PineTokenKind.Indent, next.Span));
                }
                else if (width < top)
                {
                    while (indents.Count > 1 && indents[^1] > width)
                    {
                        indents.RemoveAt(indents.Count - 1);
                        output.Add(MakeSynthetic(PineTokenKind.Dedent, next.Span));
                    }
                    if (indents[^1] != width)
                    {
                        AddDiag(diagnostics, diagnosticLines, PineDiagnosticCodes.InconsistentDedent,
                            "This line's indentation does not match any block above it.", next.Span);
                    }
                }
                continue;
            }

            if (!hasContent)
            {
                int width = IndentWidth(source, tok.Span.Start);
                if (width > 0)
                {
                    AddDiag(diagnostics, diagnosticLines, PineDiagnosticCodes.FirstStatementIndented,
                        "The first line is indented, but there is nothing above it to indent under.",
                        tok.Span);
                }
                hasContent = true;
            }

            output.Add(tok);
            lastSignificant = tok;
            if (tok.Kind == PineTokenKind.LParen || tok.Kind == PineTokenKind.LBracket) depth++;
            else if (tok.Kind == PineTokenKind.RParen || tok.Kind == PineTokenKind.RBracket)
            {
                if (depth > 0) depth--;
            }
            i++;
        }

        var (endLine, endCol) = EndPosition(source);
        var endSpan = new SourceSpan(source.Length, 0, endLine, endCol, endLine, endCol);
        if (hasContent)
        {
            if (output.Count == 0 || output[^1].Kind != PineTokenKind.Newline)
                output.Add(new PineToken(PineTokenKind.Newline, string.Empty, endSpan));
            while (indents.Count > 1)
            {
                indents.RemoveAt(indents.Count - 1);
                output.Add(new PineToken(PineTokenKind.Dedent, string.Empty, endSpan));
            }
        }
        output.Add(new PineToken(PineTokenKind.Eof, string.Empty, endSpan));
        return (output, diagnostics);
    }

    private static PineToken MakeNewline(PineToken nl) =>
        new(PineTokenKind.Newline, nl.Text, nl.Span);

    private static PineToken MakeSynthetic(PineTokenKind kind, SourceSpan at) =>
        new(kind, string.Empty, new SourceSpan(at.Start, 0, at.Line, at.Column, at.Line, at.Column));
}
