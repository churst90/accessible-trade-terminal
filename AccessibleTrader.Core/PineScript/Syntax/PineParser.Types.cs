using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Syntax;

public sealed partial class PineParser
{
    private static bool IsQualifierText(string text) =>
        text is "const" or "input" or "simple" or "series";

    private PineTypeRef ParseTypeRef()
    {
        var first = Current;
        string? qualifier = null;
        if (Current.Kind == PineTokenKind.Name && IsQualifierText(Current.Text) &&
            Peek(1).Kind == PineTokenKind.Name)
        {
            qualifier = Take().Text;
        }
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.ExpectedType,
                $"Expected a type name here, but found {TokenWord(Current)}.", Current.Span);
        }
        string name = Take().Text;
        while (Current.Kind == PineTokenKind.Dot)
        {
            Advance();
            if (Current.Kind != PineTokenKind.Name)
            {
                Error(PineDiagnosticCodes.ExpectedType,
                    $"Expected a type name after the dot, but found {TokenWord(Current)}.", Current.Span);
            }
            name += "." + Take().Text;
        }
        var args = new List<PineTypeRef>();
        if (Current.Kind == PineTokenKind.Less)
        {
            Advance();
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
            Expect(PineTokenKind.Greater, PineDiagnosticCodes.ExpectedClosing,
                "This opening angle bracket is never closed.");
        }
        bool arraySuffix = false;
        if (Current.Kind == PineTokenKind.LBracket && Peek(1).Kind == PineTokenKind.RBracket)
        {
            Advance();
            Advance();
            arraySuffix = true;
        }
        return new PineTypeRef(SpanFrom(first), qualifier, name, args, arraySuffix);
    }

    private bool TryParseTypeRefAt(int startPos, out PineTypeRef type, out int nextPos)
    {
        int savedPos = _pos;
        var savedLast = _lastSig;
        int savedDiagnostics = _diagnostics.Count;
        var savedFirst = _tokens[startPos];
        try
        {
            _pos = startPos;
            _lastSig = savedFirst;
            type = ParseTypeRef();
            nextPos = _pos;
            return true;
        }
        catch (ParseAbort)
        {
            type = null!;
            nextPos = startPos;
            return false;
        }
        finally
        {
            if (_diagnostics.Count > savedDiagnostics)
                _diagnostics.RemoveRange(savedDiagnostics, _diagnostics.Count - savedDiagnostics);
            _pos = savedPos;
            _lastSig = savedLast;
        }
    }

    private bool IsTypeDeclarationStart()
    {
        if (Current.Kind != PineTokenKind.Name || Current.Text != "type") return false;
        if (Peek(1).Kind != PineTokenKind.Name) return false;
        return Peek(2).Kind == PineTokenKind.Newline;
    }

    private bool IsEnumDeclarationStart()
    {
        if (Current.Kind != PineTokenKind.Name || Current.Text != "enum") return false;
        if (Peek(1).Kind != PineTokenKind.Name) return false;
        return Peek(2).Kind == PineTokenKind.Newline;
    }

    private bool IsFunctionDeclarationStart()
    {
        int p = _pos;
        if (p + 2 < _tokens.Count &&
            _tokens[p].Kind == PineTokenKind.Name && _tokens[p].Text == "method" &&
            _tokens[p + 1].Kind == PineTokenKind.Name &&
            _tokens[p + 2].Kind == PineTokenKind.LParen)
            p++;
        if (p >= _tokens.Count || _tokens[p].Kind != PineTokenKind.Name) return false;
        if (p + 1 >= _tokens.Count || _tokens[p + 1].Kind != PineTokenKind.LParen) return false;
        int depth = 0;
        for (int i = p + 1; i < _tokens.Count; i++)
        {
            var k = _tokens[i].Kind;
            if (k == PineTokenKind.LParen) depth++;
            else if (k == PineTokenKind.RParen)
            {
                depth--;
                if (depth == 0)
                    return i + 1 < _tokens.Count && _tokens[i + 1].Kind == PineTokenKind.Arrow;
            }
            else if (k == PineTokenKind.Eof) return false;
        }
        return false;
    }

    private PineStatement ParseFunctionDeclaration(bool export, PineToken firstToken)
    {
        bool method = false;
        if (Current.Kind == PineTokenKind.Name && Current.Text == "method" &&
            Peek(1).Kind == PineTokenKind.Name && Peek(2).Kind == PineTokenKind.LParen)
        {
            Advance();
            method = true;
        }
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.ExpectedName,
                $"Expected a function name here, but found {TokenWord(Current)}.", Current.Span);
        }
        var nameTok = Take();
        string name = nameTok.Text;
        if (Current.Kind != PineTokenKind.LParen)
        {
            Error(PineDiagnosticCodes.UnexpectedToken,
                $"Expected an opening parenthesis after the function name {name}, but found {TokenWord(Current)}.", Current.Span);
        }
        Advance();

        var parameters = new List<PineParameter>();
        if (Current.Kind != PineTokenKind.RParen)
        {
            while (true)
            {
                var pfirst = Current;
                PineTypeRef? ptype = null;
                string pname;
                SourceSpan pnameSpan = default;
                if (TryParseTypeRefAt(_pos, out var t, out int np) &&
                    np + 1 < _tokens.Count && _tokens[np].Kind == PineTokenKind.Name &&
                    _tokens[np + 1].Kind is PineTokenKind.Comma or PineTokenKind.RParen or PineTokenKind.Assign)
                {
                    ptype = t;
                    _pos = np;
                    var pnameTok = Take();
                    pname = pnameTok.Text;
                    pnameSpan = pnameTok.Span;
                }
                else
                {
                    if (Current.Kind != PineTokenKind.Name)
                    {
                        Error(PineDiagnosticCodes.ExpectedName,
                            $"Expected a parameter name, but found {TokenWord(Current)}.", Current.Span);
                    }
                    var pnameTok = Take();
                    pname = pnameTok.Text;
                    pnameSpan = pnameTok.Span;
                }
                PineExpression? def = null;
                if (Current.Kind == PineTokenKind.Assign)
                {
                    var assignTok = Take();
                    if (!IsExpressionStart(Current.Kind))
                    {
                        Error(PineDiagnosticCodes.ExpectedValue,
                            $"Expected a value after {PineSpokenText.After(assignTok)}, but found {TokenWord(Current)}.", Current.Span);
                    }
                    def = ParseExpression();
                }
                parameters.Add(new PineParameter(SpanFrom(pfirst), ptype, pname, def)
                {
                    NameSpan = pnameSpan,
                });
                if (Current.Kind == PineTokenKind.Comma)
                {
                    Advance();
                    if (Current.Kind == PineTokenKind.RParen) break;
                    continue;
                }
                break;
            }
        }
        Expect(PineTokenKind.RParen, PineDiagnosticCodes.UnclosedParenthesis,
            "This opening parenthesis is never closed.");
        if (Current.Kind != PineTokenKind.Arrow)
        {
            Error(PineDiagnosticCodes.ExpectedArrow,
                $"Expected an arrow (=>) after the parameters of {name}, but found {TokenWord(Current)}.", Current.Span);
        }
        var arrow = Take();
        var body = ParseLocalBlock(arrow, PineDiagnosticCodes.MissingFunctionBody,
            "This function has nothing after the arrow (=>).");
        return new PineFunctionDeclaration(SpanFrom(firstToken), export, method, name, parameters, body)
        {
            NameSpan = nameTok.Span,
        };
    }

    private PineStatement ParseTypeDeclaration(bool export, PineToken firstToken)
    {
        var typeTok = Take();
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.ExpectedName,
                $"Expected a type name after type, but found {TokenWord(Current)}.", Current.Span);
        }
        var typeNameTok = Take();
        string name = typeNameTok.Text;
        if (Current.Kind != PineTokenKind.Newline)
        {
            Error(PineDiagnosticCodes.MissingBlock,
                "The fields of this type need their own indented lines.", Current.Span);
        }
        Advance();
        if (Current.Kind != PineTokenKind.Indent)
        {
            Report(PineDiagnosticCodes.MissingBlock,
                "This type has no fields. Indent the next line by 4 spaces.", typeTok.Span);
            return new PineTypeDeclaration(SpanFrom(firstToken), export, name, Array.Empty<PineField>())
            {
                NameSpan = typeNameTok.Span,
            };
        }
        Advance();
        var fields = new List<PineField>();
        while (true)
        {
            SkipNewlines();
            if (Current.Kind == PineTokenKind.Dedent)
            {
                Advance();
                break;
            }
            if (Current.Kind == PineTokenKind.Eof) break;
            var ffirst = Current;
            bool varip = false;
            if (Current.Kind == PineTokenKind.Varip)
            {
                Advance();
                varip = true;
            }
            var fieldType = ParseTypeRef();
            if (Current.Kind != PineTokenKind.Name)
            {
                Error(PineDiagnosticCodes.ExpectedName,
                    $"Expected a field name, but found {TokenWord(Current)}.", Current.Span);
            }
            var fieldNameTok = Take();
            string fieldName = fieldNameTok.Text;
            PineExpression? def = null;
            if (Current.Kind == PineTokenKind.Assign)
            {
                var a = Take();
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after {PineSpokenText.After(a)}, but found {TokenWord(Current)}.", Current.Span);
                }
                def = ParseExpression();
            }
            fields.Add(new PineField(SpanFrom(ffirst), varip, fieldType, fieldName, def)
            {
                NameSpan = fieldNameTok.Span,
            });
            if (Current.Kind == PineTokenKind.Newline) Advance();
            else if (Current.Kind is PineTokenKind.Dedent or PineTokenKind.Eof) continue;
            else
            {
                Error(PineDiagnosticCodes.UnexpectedAfterStatement,
                    "There is extra text after this field.", Current.Span);
            }
        }
        return new PineTypeDeclaration(SpanFrom(firstToken), export, name, fields)
        {
            NameSpan = typeNameTok.Span,
        };
    }

    private PineStatement ParseEnumDeclaration(bool export, PineToken firstToken)
    {
        var enumTok = Take();
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.ExpectedName,
                $"Expected a name after enum, but found {TokenWord(Current)}.", Current.Span);
        }
        var enumNameTok = Take();
        string name = enumNameTok.Text;
        if (Current.Kind != PineTokenKind.Newline)
        {
            Error(PineDiagnosticCodes.MissingBlock,
                "The members of this enum need their own indented lines.", Current.Span);
        }
        Advance();
        if (Current.Kind != PineTokenKind.Indent)
        {
            Report(PineDiagnosticCodes.MissingBlock,
                "This enum has no members. Indent the next line by 4 spaces.", enumTok.Span);
            return new PineEnumDeclaration(SpanFrom(firstToken), export, name, Array.Empty<PineEnumMember>())
            {
                NameSpan = enumNameTok.Span,
            };
        }
        Advance();
        var members = new List<PineEnumMember>();
        while (true)
        {
            SkipNewlines();
            if (Current.Kind == PineTokenKind.Dedent)
            {
                Advance();
                break;
            }
            if (Current.Kind == PineTokenKind.Eof) break;
            var mfirst = Current;
            if (Current.Kind != PineTokenKind.Name)
            {
                Error(PineDiagnosticCodes.ExpectedName,
                    $"Expected a member name, but found {TokenWord(Current)}.", Current.Span);
            }
            var memberNameTok = Take();
            string memberName = memberNameTok.Text;
            PineExpression? value = null;
            if (Current.Kind == PineTokenKind.Assign)
            {
                Advance();
                if (!IsExpressionStart(Current.Kind))
                {
                    Error(PineDiagnosticCodes.ExpectedValue,
                        $"Expected a value after the equals sign, but found {TokenWord(Current)}.", Current.Span);
                }
                value = ParseExpression();
            }
            members.Add(new PineEnumMember(SpanFrom(mfirst), memberName, value)
            {
                NameSpan = memberNameTok.Span,
            });
            if (Current.Kind == PineTokenKind.Newline) Advance();
            else if (Current.Kind is PineTokenKind.Dedent or PineTokenKind.Eof) continue;
            else
            {
                Error(PineDiagnosticCodes.UnexpectedAfterStatement,
                    "There is extra text after this enum member.", Current.Span);
            }
        }
        return new PineEnumDeclaration(SpanFrom(firstToken), export, name, members)
        {
            NameSpan = enumNameTok.Span,
        };
    }

    private PineStatement ParseImportStatement()
    {
        var first = Take();
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.InvalidImport,
                $"Expected the library owner's name after import, but found {TokenWord(Current)}.", Current.Span);
        }
        string user = Take().Text;
        if (Current.Kind != PineTokenKind.Slash)
        {
            Error(PineDiagnosticCodes.InvalidImport,
                "An import needs the owner, the library and the version separated by /.", Current.Span);
        }
        Advance();
        if (Current.Kind != PineTokenKind.Name)
        {
            Error(PineDiagnosticCodes.InvalidImport,
                $"Expected a library name after the slash, but found {TokenWord(Current)}.", Current.Span);
        }
        string library = Take().Text;
        if (Current.Kind != PineTokenKind.Slash)
        {
            Error(PineDiagnosticCodes.InvalidImport,
                "An import needs the owner, the library and the version separated by /.", Current.Span);
        }
        Advance();
        if (Current.Kind != PineTokenKind.Number)
        {
            Error(PineDiagnosticCodes.InvalidImport,
                $"Expected a version number after the second slash, but found {TokenWord(Current)}.", Current.Span);
        }
        var versionTok = Take();
        if (!int.TryParse(versionTok.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int version))
        {
            Error(PineDiagnosticCodes.InvalidImport,
                "The import version must be a whole number.", versionTok.Span);
        }
        string? alias = null;
        if (Current.Kind == PineTokenKind.As)
        {
            Advance();
            if (Current.Kind != PineTokenKind.Name)
            {
                Error(PineDiagnosticCodes.ExpectedName,
                    $"Expected a name after the word as, but found {TokenWord(Current)}.", Current.Span);
            }
            alias = Take().Text;
        }
        return new PineImportStatement(SpanFrom(first), user, library, version, alias);
    }
}
