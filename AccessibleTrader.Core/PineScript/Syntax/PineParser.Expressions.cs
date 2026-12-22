using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Syntax;

public sealed partial class PineParser
{
    private PineExpression ParseExpression()
    {
        EnterNesting();
        try
        {
            return ParseTernary();
        }
        finally
        {
            ExitNesting();
        }
    }

    private PineExpression ParseTernary()
    {
        var first = Current;
        var condition = ParseOr();
        if (Current.Kind != PineTokenKind.Question) return condition;
        Advance();
        var whenTrue = ParseExpression();
        if (Current.Kind != PineTokenKind.Colon)
        {
            Error(PineDiagnosticCodes.UnexpectedToken,
                $"Expected : after the true branch of the condition, but found {TokenWord(Current)}.",
                Current.Span);
        }
        Advance();
        var whenFalse = ParseExpression();
        return new PineTernaryExpression(SpanFrom(first), condition, whenTrue, whenFalse);
    }

    private PineExpression ParseOr()
    {
        var first = Current;
        var left = ParseAnd();
        while (Current.Kind == PineTokenKind.Or)
        {
            var op = Take();
            var right = ParseRightAfter(op, ParseAnd);
            left = new PineBinaryExpression(SpanFrom(first), "or", left, right);
        }
        return left;
    }

    private PineExpression ParseAnd()
    {
        var first = Current;
        var left = ParseEquality();
        while (Current.Kind == PineTokenKind.And)
        {
            var op = Take();
            var right = ParseRightAfter(op, ParseEquality);
            left = new PineBinaryExpression(SpanFrom(first), "and", left, right);
        }
        return left;
    }

    private PineExpression ParseEquality()
    {
        var first = Current;
        var left = ParseComparison();
        while (Current.Kind is PineTokenKind.Equal or PineTokenKind.NotEqual)
        {
            var op = Take();
            var right = ParseRightAfter(op, ParseComparison);
            left = new PineBinaryExpression(SpanFrom(first), op.Text, left, right);
        }
        return left;
    }

    private PineExpression ParseComparison()
    {
        var first = Current;
        var left = ParseAdditive();
        while (Current.Kind is PineTokenKind.Less or PineTokenKind.Greater
                   or PineTokenKind.LessEqual or PineTokenKind.GreaterEqual)
        {
            var op = Take();
            var right = ParseRightAfter(op, ParseAdditive);
            left = new PineBinaryExpression(SpanFrom(first), op.Text, left, right);
        }
        return left;
    }

    private PineExpression ParseAdditive()
    {
        var first = Current;
        var left = ParseMultiplicative();
        while (Current.Kind is PineTokenKind.Plus or PineTokenKind.Minus)
        {
            var op = Take();
            var right = ParseRightAfter(op, ParseMultiplicative);
            left = new PineBinaryExpression(SpanFrom(first), op.Text, left, right);
        }
        return left;
    }

    private PineExpression ParseMultiplicative()
    {
        var first = Current;
        var left = ParseUnary();
        while (Current.Kind is PineTokenKind.Star or PineTokenKind.Slash or PineTokenKind.Percent)
        {
            var op = Take();
            var right = ParseRightAfter(op, ParseUnary);
            left = new PineBinaryExpression(SpanFrom(first), op.Text, left, right);
        }
        return left;
    }

    private PineExpression ParseRightAfter(PineToken op, Func<PineExpression> parseNext)
    {
        if (!IsExpressionStart(Current.Kind))
        {
            Error(PineDiagnosticCodes.ExpectedValue,
                $"Expected a value after {op.Text}, but found {TokenWord(Current)}.", Current.Span);
        }
        return parseNext();
    }

    private PineExpression ParseUnary()
    {
        if (Current.Kind is PineTokenKind.Plus or PineTokenKind.Minus or PineTokenKind.Not)
        {
            var op = Take();
            EnterNesting();
            try
            {
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after {op.Text}, but found {TokenWord(Current)}.", Current.Span);
                }
                var operand = ParseUnary();
                string opText = op.Kind == PineTokenKind.Not ? "not" : op.Text;
                return new PineUnaryExpression(SpanFrom(op), opText, operand);
            }
            finally
            {
                ExitNesting();
            }
        }
        return ParsePostfix();
    }

    private PineExpression ParsePostfix()
    {
        var first = Current;
        var expr = ParsePrimary();
        if (first.Kind is PineTokenKind.If or PineTokenKind.Switch
            or PineTokenKind.For or PineTokenKind.While)
            return expr;
        while (true)
        {
            if (Current.Kind == PineTokenKind.Dot)
            {
                Advance();
                if (Current.Kind != PineTokenKind.Name)
                {
                    Error(PineDiagnosticCodes.ExpectedName,
                        $"Expected a field name after the dot, but found {TokenWord(Current)}.", Current.Span);
                }
                var field = Take();
                expr = new PineMemberExpression(SpanFrom(first), expr, field.Text);
                continue;
            }
            if (Current.Kind == PineTokenKind.LBracket)
            {
                var open = Take();
                EnterNesting();
                try
                {
                    var index = ParseExpression();
                    if (Current.Kind != PineTokenKind.RBracket)
                    {
                        if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Eof or PineTokenKind.Dedent)
                        {
                            Error(PineDiagnosticCodes.UnclosedBracket,
                                "This opening bracket is never closed.", open.Span);
                        }
                        Error(PineDiagnosticCodes.ExpectedClosing,
                            $"Expected a closing bracket after the history index, but found {TokenWord(Current)}.",
                            Current.Span);
                    }
                    Advance();
                    expr = new PineHistoryExpression(SpanFrom(first), expr, index);
                }
                finally
                {
                    ExitNesting();
                }
                continue;
            }
            if (Current.Kind == PineTokenKind.Less && LooksLikeTypeArgumentsBeforeCall())
            {
                var targs = ParseCallTypeArguments();
                expr = ParseCall(first, expr, targs);
                continue;
            }
            if (Current.Kind == PineTokenKind.LParen)
            {
                expr = ParseCall(first, expr, Array.Empty<PineTypeRef>());
                continue;
            }
            break;
        }
        return expr;
    }

    private bool LooksLikeTypeArgumentsBeforeCall()
    {
        int i = _pos;
        int angle = 0;
        while (i < _tokens.Count)
        {
            var k = _tokens[i].Kind;
            if (k == PineTokenKind.Less)
            {
                angle++;
                i++;
                continue;
            }
            if (k == PineTokenKind.Greater)
            {
                angle--;
                i++;
                if (angle == 0)
                    return i < _tokens.Count && _tokens[i].Kind == PineTokenKind.LParen;
                continue;
            }
            if (k is PineTokenKind.Name or PineTokenKind.Dot or PineTokenKind.Comma
                or PineTokenKind.LBracket or PineTokenKind.RBracket)
            {
                i++;
                continue;
            }
            return false;
        }
        return false;
    }

    private List<PineTypeRef> ParseCallTypeArguments()
    {
        var open = Take();
        var args = new List<PineTypeRef>();
        if (Current.Kind != PineTokenKind.Greater)
        {
            while (true)
            {
                args.Add(ParseTypeRef());
                if (Current.Kind == PineTokenKind.Comma)
                {
                    Advance();
                    if (Current.Kind == PineTokenKind.Greater) break;
                    continue;
                }
                break;
            }
        }
        if (Current.Kind != PineTokenKind.Greater)
        {
            Error(PineDiagnosticCodes.ExpectedClosing,
                "This opening angle bracket is never closed.", open.Span);
        }
        Advance();
        return args;
    }

    private PineExpression ParseCall(
        PineToken first, PineExpression callee, IReadOnlyList<PineTypeRef> typeArguments)
    {
        var open = Take();
        EnterNesting();
        try
        {
            var args = new List<PineCallArgument>();
            if (Current.Kind != PineTokenKind.RParen)
            {
                while (true)
                {
                    if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Eof
                        or PineTokenKind.Dedent or PineTokenKind.Indent)
                    {
                        Error(PineDiagnosticCodes.UnclosedParenthesis,
                            "This opening parenthesis is never closed.", open.Span);
                    }
                    var afirst = Current;
                    if (Current.Kind == PineTokenKind.Name && Peek(1).Kind == PineTokenKind.Assign)
                    {
                        var nameTok = Take();
                        var assignTok = Take();
                        if (!IsExpressionStart(Current.Kind))
                        {
                            Error(PineDiagnosticCodes.ExpectedValue,
                                $"Expected a value after {assignTok.Text}, but found {TokenWord(Current)}.",
                                Current.Span);
                        }
                        var value = ParseExpression();
                        args.Add(new PineCallArgument(SpanFrom(nameTok), nameTok.Text, value));
                    }
                    else
                    {
                        if (!IsExpressionStart(Current.Kind))
                        {
                            Error(PineDiagnosticCodes.ExpectedValue,
                                $"Expected a value in the argument list, but found {TokenWord(Current)}.",
                                Current.Span);
                        }
                        var value = ParseExpression();
                        args.Add(new PineCallArgument(value.Span, null, value));
                    }
                    if (Current.Kind == PineTokenKind.Comma)
                    {
                        Advance();
                        if (Current.Kind == PineTokenKind.RParen) break;
                        continue;
                    }
                    if (Current.Kind == PineTokenKind.RParen) break;
                    if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Eof
                        or PineTokenKind.Dedent or PineTokenKind.Indent)
                    {
                        Error(PineDiagnosticCodes.UnclosedParenthesis,
                            "This opening parenthesis is never closed.", open.Span);
                    }
                    Error(PineDiagnosticCodes.ExpectedClosing,
                        $"Expected a comma or a closing parenthesis after the argument, but found {TokenWord(Current)}.",
                        Current.Span);
                }
            }
            Expect(PineTokenKind.RParen, PineDiagnosticCodes.UnclosedParenthesis,
                "This opening parenthesis is never closed.");
            return new PineCallExpression(SpanFrom(first), callee, typeArguments, args);
        }
        finally
        {
            ExitNesting();
        }
    }

    private PineExpression ParsePrimary()
    {
        var tok = Current;
        switch (tok.Kind)
        {
            case PineTokenKind.Number:
            {
                Advance();
                if (IsRealNumber(tok.Text))
                {
                    double.TryParse(tok.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
                    return new PineLiteralExpression(tok.Span, PineLiteralKind.Float, tok.Text, d);
                }
                if (long.TryParse(tok.Text, NumberStyles.None, CultureInfo.InvariantCulture, out long l))
                    return new PineLiteralExpression(tok.Span, PineLiteralKind.Int, tok.Text, l);
                double.TryParse(tok.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double big);
                return new PineLiteralExpression(tok.Span, PineLiteralKind.Float, tok.Text, big);
            }
            case PineTokenKind.String:
            {
                Advance();
                string value = PineLexer.UnescapeString(tok.Text);
                return new PineLiteralExpression(tok.Span, PineLiteralKind.String, tok.Text, value);
            }
            case PineTokenKind.Colour:
            {
                Advance();
                return new PineLiteralExpression(tok.Span, PineLiteralKind.Colour, tok.Text,
                    ParseColourArgument(tok.Text));
            }
            case PineTokenKind.True:
            case PineTokenKind.False:
            {
                Advance();
                return new PineLiteralExpression(tok.Span, PineLiteralKind.Bool, tok.Text,
                    tok.Kind == PineTokenKind.True);
            }
            case PineTokenKind.Name:
                Advance();
                return new PineNameExpression(tok.Span, tok.Text);
            case PineTokenKind.LParen:
            {
                Advance();
                EnterNesting();
                try
                {
                    if (!IsExpressionStart(Current.Kind))
                    {
                        Error(PineDiagnosticCodes.ExpectedValue,
                            $"Expected a value after (, but found {TokenWord(Current)}.", Current.Span);
                    }
                    var inner = ParseExpression();
                    if (Current.Kind != PineTokenKind.RParen)
                    {
                        if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Eof or PineTokenKind.Dedent)
                        {
                            Error(PineDiagnosticCodes.UnclosedParenthesis,
                                "This opening parenthesis is never closed.", tok.Span);
                        }
                        Error(PineDiagnosticCodes.ExpectedClosing,
                            $"Expected a closing parenthesis, but found {TokenWord(Current)}.", Current.Span);
                    }
                    Advance();
                    return inner;
                }
                finally
                {
                    ExitNesting();
                }
            }
            case PineTokenKind.LBracket:
            {
                Advance();
                EnterNesting();
                try
                {
                    var items = new List<PineExpression>();
                    if (Current.Kind != PineTokenKind.RBracket)
                    {
                        while (true)
                        {
                            if (!IsExpressionStart(Current.Kind))
                            {
                                if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Eof or PineTokenKind.Dedent)
                                {
                                    Error(PineDiagnosticCodes.UnclosedBracket,
                                        "This opening bracket is never closed.", tok.Span);
                                }
                                Error(PineDiagnosticCodes.ExpectedValue,
                                    $"Expected a value in the brackets, but found {TokenWord(Current)}.",
                                    Current.Span);
                            }
                            items.Add(ParseExpression());
                            if (Current.Kind == PineTokenKind.Comma)
                            {
                                Advance();
                                if (Current.Kind == PineTokenKind.RBracket) break;
                                continue;
                            }
                            break;
                        }
                    }
                    if (Current.Kind != PineTokenKind.RBracket)
                    {
                        if (Current.Kind is PineTokenKind.Newline or PineTokenKind.Eof or PineTokenKind.Dedent)
                        {
                            Error(PineDiagnosticCodes.UnclosedBracket,
                                "This opening bracket is never closed.", tok.Span);
                        }
                        Error(PineDiagnosticCodes.ExpectedClosing,
                            $"Expected a closing bracket, but found {TokenWord(Current)}.", Current.Span);
                    }
                    Advance();
                    return new PineTupleExpression(SpanFrom(tok), items);
                }
                finally
                {
                    ExitNesting();
                }
            }
            case PineTokenKind.If:
            case PineTokenKind.Switch:
            case PineTokenKind.For:
            case PineTokenKind.While:
                return ParseStructureExpression();
            default:
                Error(PineDiagnosticCodes.ExpectedValue,
                    $"Expected a value, but found {TokenWord(Current)}.", Current.Span);
                return null!;
        }
    }

    private static uint ParseColourArgument(string text)
    {
        string hex = text[1..];
        uint raw = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (hex.Length == 6) return 0xFF000000u | raw;
        return (raw >> 8) | ((raw & 0xFFu) << 24);
    }
}
