namespace AccessibleTrader.Core.PineScript.Syntax;

public sealed partial class PineParser
{
    private PineExpression ParseStructureExpression()
    {
        return Current.Kind switch
        {
            PineTokenKind.If => ParseIfExpression(),
            PineTokenKind.Switch => ParseSwitchExpression(),
            PineTokenKind.For => ParseForExpression(),
            PineTokenKind.While => ParseWhileExpression(),
            _ => throw new InvalidOperationException("not a structure"),
        };
    }

    private PineStatement ParseLocalBlock(PineToken header, string missingCode, string missingMessage)
    {
        if (Current.Kind == PineTokenKind.Newline)
        {
            Advance();
            if (Current.Kind == PineTokenKind.Indent)
            {
                Advance();
                var statements = ParseStatementList(stopAtDedent: true);
                if (Current.Kind == PineTokenKind.Dedent) Advance();
                return MakeBlock(statements);
            }
            Report(missingCode, missingMessage, header.Span);
            return EmptyBlock();
        }
        if (Current.Kind is PineTokenKind.Dedent or PineTokenKind.Eof)
        {
            Report(missingCode, missingMessage, header.Span);
            return EmptyBlock();
        }
        return ParseInlineBody();
    }

    private PineBlockStatement EmptyBlock() =>
        new(SourceSpan.EmptyAt(Current.Span.Start, Current.Span.Line, Current.Span.Column),
            Array.Empty<PineStatement>());

    private static PineBlockStatement MakeBlock(List<PineStatement> statements)
    {
        if (statements.Count == 0)
            return new PineBlockStatement(SourceSpan.EmptyAt(0, 1, 1), statements);
        return new PineBlockStatement(
            SourceSpan.Combine(statements[0].Span, statements[^1].Span), statements);
    }

    private PineStatement ParseInlineBody()
    {
        var statements = ParseStatementsOnLine();
        if (statements.Count == 1) return statements[0];
        return new PineBlockStatement(
            SourceSpan.Combine(statements[0].Span, statements[^1].Span), statements);
    }

    private PineExpression ParseIfExpression()
    {
        var ifTok = Take();
        EnterNesting();
        try
        {
            if (!IsExpressionStart(Current.Kind))
            {
                Error(PineDiagnosticCodes.ExpectedValue,
                    $"Expected a condition after the word if, but found {TokenWord(Current)}.", Current.Span);
            }
            var condition = ParseExpression();
            var thenBody = ParseLocalBlock(ifTok, PineDiagnosticCodes.MissingIfBody,
                "This if has nothing inside it. Indent the next line by 4 spaces.");
            var elifs = new List<PineElseIfClause>();
            PineStatement? elseBody = null;
            while (true)
            {
                int idx = _pos;
                while (idx < _tokens.Count - 1 && _tokens[idx].Kind == PineTokenKind.Newline) idx++;
                if (_tokens[idx].Kind != PineTokenKind.Else) break;
                _pos = idx;
                var elseTok = Take();
                if (Current.Kind == PineTokenKind.If)
                {
                    var elifTok = Take();
                    if (!IsExpressionStart(Current.Kind))
                    {
                        Error(PineDiagnosticCodes.ExpectedValue,
                            $"Expected a condition after the word if, but found {TokenWord(Current)}.", Current.Span);
                    }
                    var elifCondition = ParseExpression();
                    var elifBody = ParseLocalBlock(elifTok, PineDiagnosticCodes.MissingIfBody,
                        "This if has nothing inside it. Indent the next line by 4 spaces.");
                    elifs.Add(new PineElseIfClause(SpanFrom(elseTok), elifCondition, elifBody));
                    continue;
                }
                elseBody = ParseLocalBlock(elseTok, PineDiagnosticCodes.MissingElseBody,
                    "This else has nothing inside it. Indent the next line by 4 spaces.");
                break;
            }
            return new PineIfExpression(SpanFrom(ifTok), condition, thenBody, elifs, elseBody);
        }
        finally
        {
            ExitNesting();
        }
    }

    private PineExpression ParseForExpression()
    {
        var forTok = Take();
        EnterNesting();
        try
        {
            if (Current.Kind == PineTokenKind.LBracket)
            {
                Advance();
                var variables = new List<string>();
                while (true)
                {
                    if (Current.Kind != PineTokenKind.Name)
                    {
                        Error(PineDiagnosticCodes.ExpectedName,
                            $"Expected a loop variable, but found {TokenWord(Current)}.", Current.Span);
                    }
                    variables.Add(Take().Text);
                    if (Current.Kind == PineTokenKind.Comma)
                    {
                        Advance();
                        if (Current.Kind == PineTokenKind.RBracket) break;
                        continue;
                    }
                    break;
                }
                if (Current.Kind != PineTokenKind.RBracket)
                {
                    Error(PineDiagnosticCodes.UnclosedBracket,
                        "This opening bracket is never closed.", forTok.Span);
                }
                Advance();
                if (Current.Kind != PineTokenKind.In)
                {
                    Error(PineDiagnosticCodes.UnexpectedToken,
                        $"Expected the word in after the loop variables, but found {TokenWord(Current)}.", Current.Span);
                }
                Advance();
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after the word in, but found {TokenWord(Current)}.", Current.Span);
                }
                var collection = ParseExpression();
                var body = ParseLocalBlock(forTok, PineDiagnosticCodes.MissingForBody,
                    "This for has nothing inside it. Indent the next line by 4 spaces.");
                return new PineForInExpression(SpanFrom(forTok), variables, collection, body);
            }

            if (Current.Kind != PineTokenKind.Name)
            {
                Error(PineDiagnosticCodes.ExpectedName,
                    $"Expected a loop variable after for, but found {TokenWord(Current)}.", Current.Span);
            }
            string iterator = Take().Text;
            if (Current.Kind == PineTokenKind.In)
            {
                Advance();
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after the word in, but found {TokenWord(Current)}.", Current.Span);
                }
                var collection = ParseExpression();
                var body = ParseLocalBlock(forTok, PineDiagnosticCodes.MissingForBody,
                    "This for has nothing inside it. Indent the next line by 4 spaces.");
                return new PineForInExpression(SpanFrom(forTok), new[] { iterator }, collection, body);
            }
            if (Current.Kind == PineTokenKind.Assign)
            {
                Advance();
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after the equals sign, but found {TokenWord(Current)}.", Current.Span);
                }
                var from = ParseExpression();
                if (Current.Kind != PineTokenKind.To)
                {
                    Error(PineDiagnosticCodes.UnexpectedToken,
                        $"Expected the word to after the start of the loop, but found {TokenWord(Current)}.", Current.Span);
                }
                Advance();
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after the word to, but found {TokenWord(Current)}.", Current.Span);
                }
                var to = ParseExpression();
                PineExpression? by = null;
                if (Current.Kind == PineTokenKind.By)
                {
                    Advance();
                    if (!IsExpressionStart(Current.Kind))
                    {
                        Error(PineDiagnosticCodes.ExpectedValue,
                            $"Expected a value after the word by, but found {TokenWord(Current)}.", Current.Span);
                    }
                    by = ParseExpression();
                }
                var body = ParseLocalBlock(forTok, PineDiagnosticCodes.MissingForBody,
                    "This for has nothing inside it. Indent the next line by 4 spaces.");
                return new PineForToExpression(SpanFrom(forTok), iterator, from, to, by, body);
            }
            Error(PineDiagnosticCodes.UnexpectedToken,
                $"Expected an equals sign or the word in after the loop variable {iterator}, but found {TokenWord(Current)}.",
                Current.Span);
            return null!;
        }
        finally
        {
            ExitNesting();
        }
    }

    private PineExpression ParseWhileExpression()
    {
        var whileTok = Take();
        EnterNesting();
        try
        {
            if (!IsExpressionStart(Current.Kind))
            {
                Error(PineDiagnosticCodes.ExpectedValue,
                    $"Expected a condition after while, but found {TokenWord(Current)}.", Current.Span);
            }
            var condition = ParseExpression();
            var body = ParseLocalBlock(whileTok, PineDiagnosticCodes.MissingWhileBody,
                "This while has nothing inside it. Indent the next line by 4 spaces.");
            return new PineWhileExpression(SpanFrom(whileTok), condition, body);
        }
        finally
        {
            ExitNesting();
        }
    }

    private PineExpression ParseSwitchExpression()
    {
        var switchTok = Take();
        EnterNesting();
        try
        {
            PineExpression? subject = null;
            if (Current.Kind is not (PineTokenKind.Newline or PineTokenKind.Dedent or PineTokenKind.Eof))
            {
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after switch, but found {TokenWord(Current)}.", Current.Span);
                }
                subject = ParseExpression();
            }
            if (Current.Kind != PineTokenKind.Newline)
            {
                Error(PineDiagnosticCodes.MissingBlock,
                    "The cases of this switch need their own indented lines.", Current.Span);
            }
            Advance();
            if (Current.Kind != PineTokenKind.Indent)
            {
                Report(PineDiagnosticCodes.MissingSwitchBody,
                    "This switch has no cases. Indent the next line by 4 spaces.", switchTok.Span);
                return new PineSwitchExpression(SpanFrom(switchTok), subject,
                    Array.Empty<PineSwitchCase>(), null);
            }
            Advance();
            var cases = new List<PineSwitchCase>();
            PineSwitchCase? defaultCase = null;
            while (true)
            {
                SkipNewlines();
                if (Current.Kind == PineTokenKind.Dedent)
                {
                    Advance();
                    break;
                }
                if (Current.Kind == PineTokenKind.Eof) break;
                var cfirst = Current;
                if (Current.Kind == PineTokenKind.Arrow)
                {
                    Advance();
                    var body = ParseLocalBlock(cfirst, PineDiagnosticCodes.MissingSwitchBody,
                        "This switch case has nothing inside it. Indent the next line by 4 spaces.");
                    defaultCase = new PineSwitchCase(SpanFrom(cfirst), null, body);
                    continue;
                }
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a case value or an arrow (=>), but found {TokenWord(Current)}.", Current.Span);
                }
                var pattern = ParseExpression();
                if (Current.Kind != PineTokenKind.Arrow)
                {
                    Error(PineDiagnosticCodes.ExpectedArrow,
                        $"Expected an arrow (=>) after the case value, but found {TokenWord(Current)}.", Current.Span);
                }
                var arrow = Take();
                var caseBody = ParseLocalBlock(arrow, PineDiagnosticCodes.MissingSwitchBody,
                    "This switch case has nothing inside it. Indent the next line by 4 spaces.");
                cases.Add(new PineSwitchCase(SpanFrom(cfirst), pattern, caseBody));
            }
            return new PineSwitchExpression(SpanFrom(switchTok), subject, cases, defaultCase);
        }
        finally
        {
            ExitNesting();
        }
    }
}
