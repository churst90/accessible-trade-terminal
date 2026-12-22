namespace AccessibleTrader.Core.PineScript.Syntax;

public sealed partial class PineParser
{
    private const int MaxNesting = 256;
    private readonly string _source;
    private readonly List<PineToken> _tokens;
    private readonly List<PineDiagnostic> _diagnostics;
    private readonly HashSet<int> _diagnosticLines;
    private readonly List<PineComment> _comments;
    private readonly List<PineAnnotation> _annotations;
    private readonly int[] _matchingAngles;
    private int _pos;
    private PineToken _lastSig;
    private int _nesting;

    private sealed class ParseAbort : Exception
    {
    }

    private PineParser(string source, PineLexResult lex)
    {
        _source = source;
        _tokens = new List<PineToken>(lex.Tokens);
        _diagnostics = new List<PineDiagnostic>(lex.Diagnostics);
        _diagnosticLines = new HashSet<int>();
        foreach (var d in _diagnostics)
        {
            if (d.Code is not (PineDiagnosticCodes.MissingVersion or
                PineDiagnosticCodes.UnsupportedVersion or PineDiagnosticCodes.BadVersionLine))
                _diagnosticLines.Add(d.Span.Line);
        }
        _comments = new List<PineComment>(lex.Comments);
        _annotations = new List<PineAnnotation>(lex.Annotations);
        _lastSig = _tokens.Count > 0 ? _tokens[0] : new PineToken(
            PineTokenKind.Eof, string.Empty, SourceSpan.EmptyAt(0, 1, 1));
        _matchingAngles = BuildMatchingAngles(_tokens);
    }

    private static int[] BuildMatchingAngles(List<PineToken> tokens)
    {
        var match = new int[tokens.Count];
        Array.Fill(match, -1);
        var stack = new Stack<int>();
        for (int i = 0; i < tokens.Count; i++)
        {
            var k = tokens[i].Kind;
            if (k == PineTokenKind.Less)
            {
                stack.Push(i);
            }
            else if (k == PineTokenKind.Greater)
            {
                if (stack.Count > 0) match[stack.Pop()] = i;
            }
            else if (k is not (PineTokenKind.Name or PineTokenKind.Dot or PineTokenKind.Comma
                     or PineTokenKind.LBracket or PineTokenKind.RBracket))
            {
                stack.Clear();
            }
        }
        return match;
    }

    public static PineSyntaxTree Parse(string source)
    {
        source ??= string.Empty;
        var lex = PineLexer.Lex(source);
        var parser = new PineParser(source, lex);
        return parser.ParseTree();
    }

    private PineSyntaxTree ParseTree()
    {
        int? version = null;
        PineAnnotation? versionAnn = null;
        foreach (var a in _annotations)
        {
            if (string.Equals(a.Name, "version", StringComparison.Ordinal))
            {
                versionAnn = a;
                break;
            }
        }
        if (versionAnn is null)
        {
            Report(PineDiagnosticCodes.MissingVersion,
                "This script has no //@version line; only versions 5 and 6 run here.",
                FirstLineSpan());
        }
        else if (int.TryParse(versionAnn.Text, System.Globalization.NumberStyles.Integer,
                     System.Globalization.CultureInfo.InvariantCulture, out int v))
        {
            version = v;
            if (v < 5 || v > 6)
            {
                Report(PineDiagnosticCodes.UnsupportedVersion,
                    $"This script is version {v}; only versions 5 and 6 run here.",
                    versionAnn.Span);
            }
        }
        else
        {
            Report(PineDiagnosticCodes.BadVersionLine,
                "The //@version line needs a version number, like //@version=6.",
                versionAnn.Span);
        }

        var statements = ParseStatementList(stopAtDedent: false);
        return new PineSyntaxTree(_source, statements, version, _annotations, _comments, _diagnostics);
    }

    private SourceSpan FirstLineSpan()
    {
        int end = 0;
        while (end < _source.Length && _source[end] != '\r' && _source[end] != '\n') end++;
        int endCol = end == 0 ? 1 : end;
        return new SourceSpan(0, end, 1, 1, 1, endCol);
    }

    private PineToken Current => _tokens[_pos];

    private PineToken Peek(int ahead)
    {
        int index = _pos + ahead;
        return index < _tokens.Count ? _tokens[index] : _tokens[^1];
    }

    private void Advance()
    {
        var t = _tokens[_pos];
        if (t.Kind is not (PineTokenKind.Newline or PineTokenKind.Indent or PineTokenKind.Dedent or PineTokenKind.Eof))
            _lastSig = t;
        if (_pos < _tokens.Count - 1) _pos++;
    }

    private PineToken Take()
    {
        var t = Current;
        Advance();
        return t;
    }

    private void Report(string code, string message, SourceSpan span)
    {
        bool isVersionCode = code is PineDiagnosticCodes.MissingVersion
            or PineDiagnosticCodes.UnsupportedVersion or PineDiagnosticCodes.BadVersionLine;
        if (!isVersionCode)
        {
            if (!_diagnosticLines.Add(span.Line)) return;
        }
        _diagnostics.Add(new PineDiagnostic(code, message, span));
    }

    private void Error(string code, string message, SourceSpan span)
    {
        Report(code, message, span);
        throw new ParseAbort();
    }

    private static string TokenWord(PineToken token) => PineSpokenText.Found(token);

    private void EnterNesting()
    {
        if (_nesting >= MaxNesting)
            Error(PineDiagnosticCodes.TooDeep, "This line has too many brackets or calls inside each other.", Current.Span);
        _nesting++;
    }

    private void ExitNesting() => _nesting--;

    private SourceSpan SpanFrom(PineToken first) => SourceSpan.Combine(first.Span, _lastSig.Span);

    private SourceSpan SpanBetween(PineToken first, PineToken last) => SourceSpan.Combine(first.Span, last.Span);

    private void SkipNewlines()
    {
        while (Current.Kind == PineTokenKind.Newline) Advance();
    }

    private void RecoverStatement()
    {
        while (Current.Kind is not (PineTokenKind.Newline or PineTokenKind.Dedent or PineTokenKind.Eof))
            Advance();
        if (Current.Kind == PineTokenKind.Newline) Advance();
        if (Current.Kind == PineTokenKind.Indent)
        {
            int level = 1;
            Advance();
            while (level > 0 && Current.Kind != PineTokenKind.Eof)
            {
                if (Current.Kind == PineTokenKind.Indent) level++;
                else if (Current.Kind == PineTokenKind.Dedent) level--;
                Advance();
            }
        }
    }

    private List<PineStatement> ParseStatementList(bool stopAtDedent)
    {
        var result = new List<PineStatement>();
        while (true)
        {
            SkipNewlines();
            if (Current.Kind == PineTokenKind.Eof) break;
            if (Current.Kind == PineTokenKind.Dedent)
            {
                if (stopAtDedent) break;
                Advance();
                continue;
            }
            if (Current.Kind == PineTokenKind.Indent)
            {
                Report(PineDiagnosticCodes.UnexpectedToken,
                    "This line is indented, but nothing opens a block above it.", Current.Span);
                Advance();
                continue;
            }
            try
            {
                var statements = ParseStatementsOnLine();
                foreach (var s in statements) result.Add(s);
            }
            catch (ParseAbort)
            {
                RecoverStatement();
                continue;
            }

            if (Current.Kind == PineTokenKind.Newline)
            {
                Advance();
            }
            else if (Current.Kind is PineTokenKind.Dedent or PineTokenKind.Eof or PineTokenKind.Indent)
            {
            }
            else if (Current.Span.Line > _lastSig.Span.Line)
            {
            }
            else
            {
                Report(PineDiagnosticCodes.UnexpectedAfterStatement,
                    "There is extra text at the end of this line.", Current.Span);
                RecoverStatement();
            }
        }
        return result;
    }

    private List<PineStatement> ParseStatementsOnLine()
    {
        var first = Current;
        if (first.Kind is PineTokenKind.If or PineTokenKind.For or PineTokenKind.While or PineTokenKind.Switch)
        {
            var structure = ParseStructureExpression();
            return new List<PineStatement> { new PineExpressionStatement(structure.Span, structure) };
        }
        if (first.Kind == PineTokenKind.Export)
        {
            var exportTok = Take();
            if (Current.Kind == PineTokenKind.Name && Current.Text == "type" && IsTypeDeclarationStart())
                return new List<PineStatement> { ParseTypeDeclaration(true, exportTok) };
            if (Current.Kind == PineTokenKind.Name && Current.Text == "enum" && IsEnumDeclarationStart())
                return new List<PineStatement> { ParseEnumDeclaration(true, exportTok) };
            return new List<PineStatement> { ParseFunctionDeclaration(true, exportTok) };
        }
        if (first.Kind == PineTokenKind.Name && first.Text == "type" && IsTypeDeclarationStart())
            return new List<PineStatement> { ParseTypeDeclaration(false, first) };
        if (first.Kind == PineTokenKind.Name && first.Text == "enum" && IsEnumDeclarationStart())
            return new List<PineStatement> { ParseEnumDeclaration(false, first) };
        if (IsFunctionDeclarationStart())
            return new List<PineStatement> { ParseFunctionDeclaration(false, first) };

        var list = new List<PineStatement>();
        while (true)
        {
            list.Add(ParseSimpleStatement());
            if (Current.Kind == PineTokenKind.Comma)
            {
                Advance();
                if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Dedent or PineTokenKind.Eof or PineTokenKind.Indent)
                    break;
                continue;
            }
            break;
        }
        return list;
    }

    private PineStatement ParseSimpleStatement()
    {
        if (Current.Kind == PineTokenKind.Break)
        {
            var tok = Take();
            return new PineBreakStatement(tok.Span);
        }
        if (Current.Kind == PineTokenKind.Continue)
        {
            var tok = Take();
            return new PineContinueStatement(tok.Span);
        }
        if (Current.Kind == PineTokenKind.Import) return ParseImportStatement();
        if (Current.Kind == PineTokenKind.Else)
            Error(PineDiagnosticCodes.ElseWithoutIf,
                "This else has no matching if above it at the same indentation.", Current.Span);

        int opIndex = FindAssignmentOperator();
        if (opIndex >= 0)
        {
            var opKind = _tokens[opIndex].Kind;
            if (opKind == PineTokenKind.Assign) return ParseDeclaration(opIndex);
            return ParseAssignment(opIndex);
        }

        var expr = ParseExpression();
        return new PineExpressionStatement(expr.Span, expr);
    }

    private int FindAssignmentOperator()
    {
        int depth = 0;
        for (int i = _pos; i < _tokens.Count; i++)
        {
            var k = _tokens[i].Kind;
            if (k is PineTokenKind.Newline or PineTokenKind.Dedent or PineTokenKind.Eof or PineTokenKind.Indent)
                break;
            if (k is PineTokenKind.LParen or PineTokenKind.LBracket) depth++;
            else if (k is PineTokenKind.RParen or PineTokenKind.RBracket)
            {
                if (depth > 0) depth--;
            }
            else if (depth == 0)
            {
                if (k == PineTokenKind.Less)
                {
                    int close = _matchingAngles[i];
                    if (close >= 0)
                    {
                        i = close;
                        continue;
                    }
                }
                if (k == PineTokenKind.Comma) break;
                if (k is PineTokenKind.Assign or PineTokenKind.Reassign or
                    PineTokenKind.PlusEqual or PineTokenKind.MinusEqual or
                    PineTokenKind.StarEqual or PineTokenKind.SlashEqual or PineTokenKind.PercentEqual)
                    return i;
            }
        }
        return -1;
    }

    private PineStatement ParseDeclaration(int opIndex)
    {
        var first = Current;
        var mode = PineDeclarationMode.None;
        if (Current.Kind is PineTokenKind.Var or PineTokenKind.Varip)
        {
            mode = Current.Kind == PineTokenKind.Var ? PineDeclarationMode.Var : PineDeclarationMode.Varip;
            Advance();
        }

        if (Current.Kind == PineTokenKind.LBracket)
        {
            Advance();
            var names = new List<string>();
            var nameSpans = new List<SourceSpan>();
            while (true)
            {
                if (Current.Kind != PineTokenKind.Name)
                    Error(PineDiagnosticCodes.ExpectedName,
                        $"Expected a name in the tuple, but found {TokenWord(Current)}.", Current.Span);
                var tupleNameTok = Take();
                names.Add(tupleNameTok.Text);
                nameSpans.Add(tupleNameTok.Span);
                if (Current.Kind == PineTokenKind.Comma)
                {
                    Advance();
                    if (Current.Kind == PineTokenKind.RBracket) break;
                    continue;
                }
                break;
            }
            Expect(PineTokenKind.RBracket, PineDiagnosticCodes.ExpectedClosing,
                "This opening bracket is never closed.");
            var assignTok = Expect(PineTokenKind.Assign, PineDiagnosticCodes.UnexpectedToken,
                $"Expected an equals sign after the tuple, but found {TokenWord(Current)}.");
            var tupleValue = ParseValueAfter(assignTok);
            return new PineTupleDeclaration(SpanFrom(first), names, tupleValue)
            {
                NameSpans = nameSpans,
            };
        }

        PineTypeRef? type = null;
        string name;
        SourceSpan nameSpan = default;
        if (Current.Kind == PineTokenKind.Name && _pos + 1 == opIndex)
        {
            var declNameTok = Take();
            name = declNameTok.Text;
            nameSpan = declNameTok.Span;
        }
        else if (TryParseTypeRefAt(_pos, out var parsedType, out int nextPos) &&
                 nextPos + 1 == opIndex && _tokens[nextPos].Kind == PineTokenKind.Name)
        {
            type = parsedType;
            _pos = nextPos;
            var declNameTok = Take();
            name = declNameTok.Text;
            nameSpan = declNameTok.Span;
        }
        else
        {
            Error(PineDiagnosticCodes.ExpectedName,
                $"Expected a name here, but found {TokenWord(Current)}.", Current.Span);
            name = string.Empty;
        }

        Expect(PineTokenKind.Assign, PineDiagnosticCodes.UnexpectedToken,
            $"Expected an equals sign after {name}, but found {TokenWord(Current)}.");
        var value = ParseValueAfter(_tokens[_pos - 1]);
        return new PineVariableDeclaration(SpanFrom(first), mode, type, name, value)
        {
            NameSpan = nameSpan,
        };
    }

    private PineStatement ParseAssignment(int opIndex)
    {
        var first = Current;
        var target = ParseAssignmentTarget();
        if (_pos != opIndex)
        {
            Error(PineDiagnosticCodes.UnexpectedToken,
                $"Expected a colon-equals sign or another assignment sign here, but found {TokenWord(Current)}.", Current.Span);
        }
        if (target is not (PineNameExpression or PineMemberExpression))
        {
            Error(PineDiagnosticCodes.InvalidAssignmentTarget,
                "Only a name or a field can be assigned to here.", target.Span);
        }
        var op = Take();
        var value = ParseValueAfter(op);
        if (op.Kind == PineTokenKind.Reassign)
            return new PineReassignment(SpanFrom(first), target, value);
        return new PineCompoundAssignment(SpanFrom(first), op.Text, target, value);
    }

    private PineExpression ParseAssignmentTarget()
    {
        var first = Current;
        if (Current.Kind == PineTokenKind.LParen)
        {
            Advance();
            var inner = ParseAssignmentTarget();
            Expect(PineTokenKind.RParen, PineDiagnosticCodes.UnclosedParenthesis,
                "This opening parenthesis is never closed.");
            return inner;
        }
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.InvalidAssignmentTarget,
                $"Expected a name to assign to, but found {TokenWord(Current)}.", Current.Span);
        }
        var nameTok = Take();
        PineExpression expr = new PineNameExpression(nameTok.Span, nameTok.Text);
        while (Current.Kind == PineTokenKind.Dot)
        {
            Advance();
            if (Current.Kind != PineTokenKind.Name)
            {
                Error(PineDiagnosticCodes.ExpectedName,
                    $"Expected a name after the dot, but found {TokenWord(Current)}.", Current.Span);
            }
            var field = Take();
            expr = new PineMemberExpression(SourceSpan.Combine(expr.Span, field.Span), expr, field.Text);
        }
        return expr;
    }

    private PineExpression ParseValueAfter(PineToken op)
    {
        if (!IsExpressionStart(Current.Kind))
        {
            Error(PineDiagnosticCodes.ExpectedValue,
                $"Expected a value after {PineSpokenText.After(op)}, but found {TokenWord(Current)}.", Current.Span);
        }
        return ParseExpression();
    }

    private PineToken Expect(PineTokenKind kind, string code, string message)
    {
        if (Current.Kind != kind) Error(code, message, Current.Span);
        return Take();
    }

    private static bool IsExpressionStart(PineTokenKind kind) => kind is
        PineTokenKind.Name or PineTokenKind.Number or PineTokenKind.String or
        PineTokenKind.Colour or PineTokenKind.True or PineTokenKind.False or
        PineTokenKind.LParen or PineTokenKind.LBracket or PineTokenKind.Plus or
        PineTokenKind.Minus or PineTokenKind.Not or PineTokenKind.If or
        PineTokenKind.Switch or PineTokenKind.For or PineTokenKind.While;

    private static bool IsRealNumber(string text) => text.Contains('.') || text.Contains('e') || text.Contains('E');
}
