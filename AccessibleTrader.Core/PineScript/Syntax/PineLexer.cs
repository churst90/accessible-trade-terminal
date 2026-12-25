using System.Globalization;
using System.Text;

namespace AccessibleTrader.Core.PineScript.Syntax;

public sealed record PineLexResult(
    IReadOnlyList<PineToken> Tokens,
    IReadOnlyList<PineComment> Comments,
    IReadOnlyList<PineAnnotation> Annotations,
    IReadOnlyList<PineDiagnostic> Diagnostics);

public sealed class PineLexer
{
    private readonly string _source;
    private readonly List<PineToken> _raw = new();
    private readonly List<PineComment> _comments = new();
    private readonly List<PineAnnotation> _annotations = new();
    private readonly List<PineDiagnostic> _diagnostics = new();
    private readonly HashSet<int> _diagnosticLines = new();
    private int _offset;
    private int _line = 1;
    private int _col = 1;
    private int _lastLine = 1;
    private int _lastCol = 1;

    private PineLexer(string source) => _source = source;

    public static PineLexResult Lex(string source)
    {
        var lexer = new PineLexer(source ?? string.Empty);
        lexer.TokenizeRaw();
        var (tokens, lineDiagnostics) = PineLexerLines.Apply(
            lexer._raw, lexer._source, lexer._diagnostics);
        return new PineLexResult(tokens, lexer._comments, lexer._annotations, lineDiagnostics);
    }

    public static string UnescapeString(string raw)
    {
        if (raw.Length < 2) return string.Empty;
        char quote = raw[0];
        int end = raw.Length;
        if (raw[^1] == quote) end = raw.Length - 1;
        var sb = new StringBuilder(end - 1);
        for (int i = 1; i < end; i++)
        {
            char c = raw[i];
            if (c == '\\' && i + 1 < end)
            {
                i++;
                char e = raw[i];
                if (e == '\r' || e == '\n')
                {
                    if (e == '\r' && i + 1 < end && raw[i + 1] == '\n') i++;
                    continue;
                }
                sb.Append(e switch
                {
                    'n' => '\n',
                    't' => '\t',
                    'r' => '\r',
                    _ => e,
                });
                continue;
            }
            if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < end && raw[i + 1] == '\n') i++;
                while (i + 1 < end && (raw[i + 1] == ' ' || raw[i + 1] == '\t' || raw[i + 1] == '\f'))
                    i++;
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private void TokenizeRaw()
    {
        while (_offset < _source.Length)
        {
            char c = _source[_offset];
            if (c == ' ' || c == '\t' || c == '\f')
            {
                Step();
                continue;
            }
            if (c == '\r' || c == '\n')
            {
                int start = _offset;
                int sl = _line, sc = _col;
                ConsumeNewline();
                int len = _offset - start;
                _raw.Add(new PineToken(PineTokenKind.Newline, _source.Substring(start, len),
                    new SourceSpan(start, len, sl, sc, sl, sc)));
                continue;
            }
            if (c == '/' && Peek(1) == '/')
            {
                ScanComment();
                continue;
            }
            if (IsNameStart(c))
            {
                ScanName();
                continue;
            }
            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Peek(1))))
            {
                ScanNumber();
                continue;
            }
            if (c == '"' || c == '\'')
            {
                ScanString();
                continue;
            }
            if (c == '#')
            {
                ScanColour();
                continue;
            }
            ScanOperator();
        }
    }

    private char Peek(int ahead) =>
        _offset + ahead < _source.Length ? _source[_offset + ahead] : '\0';

    private void MarkChar()
    {
        _lastLine = _line;
        _lastCol = _col;
    }

    private void Step()
    {
        MarkChar();
        _offset++;
        _col++;
    }

    private void ConsumeNewline()
    {
        MarkChar();
        if (_source[_offset] == '\r')
        {
            _offset++;
            if (_offset < _source.Length && _source[_offset] == '\n') _offset++;
        }
        else
        {
            _offset++;
        }
        _line++;
        _col = 1;
    }

    private SourceSpan SpanFrom(int start, int startLine, int startCol, int endOffset)
    {
        int len = endOffset - start;
        if (len <= 0) return new SourceSpan(start, 0, startLine, startCol, startLine, startCol);
        return new SourceSpan(start, len, startLine, startCol, _lastLine, _lastCol);
    }

    private void Emit(PineTokenKind kind, int start, int startLine, int startCol, string? text = null)
    {
        int len = _offset - start;
        var span = SpanFrom(start, startLine, startCol, _offset);
        _raw.Add(new PineToken(kind, text ?? _source.Substring(start, len), span));
    }

    private static bool IsNameStart(char c) =>
        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_';

    private static bool IsNameContinue(char c) => IsNameStart(c) || char.IsAsciiDigit(c);

    private void ScanName()
    {
        int start = _offset, sl = _line, sc = _col;
        Step();
        while (_offset < _source.Length && IsNameContinue(_source[_offset])) Step();
        string text = _source.Substring(start, _offset - start);
        var kind = text switch
        {
            "and" => PineTokenKind.And,
            "or" => PineTokenKind.Or,
            "not" => PineTokenKind.Not,
            "if" => PineTokenKind.If,
            "else" => PineTokenKind.Else,
            "switch" => PineTokenKind.Switch,
            "for" => PineTokenKind.For,
            "to" => PineTokenKind.To,
            "by" => PineTokenKind.By,
            "in" => PineTokenKind.In,
            "while" => PineTokenKind.While,
            "break" => PineTokenKind.Break,
            "continue" => PineTokenKind.Continue,
            "var" => PineTokenKind.Var,
            "varip" => PineTokenKind.Varip,
            "import" => PineTokenKind.Import,
            "export" => PineTokenKind.Export,
            "as" => PineTokenKind.As,
            "true" => PineTokenKind.True,
            "false" => PineTokenKind.False,
            _ => PineTokenKind.Name,
        };
        Emit(kind, start, sl, sc, text);
    }

    private void ScanNumber()
    {
        int start = _offset, sl = _line, sc = _col;
        bool isFloat = false;
        if (_source[_offset] == '.')
        {
            isFloat = true;
            Step();
            while (_offset < _source.Length && char.IsAsciiDigit(_source[_offset])) Step();
        }
        else
        {
            while (_offset < _source.Length && char.IsAsciiDigit(_source[_offset])) Step();
            if (_offset < _source.Length && _source[_offset] == '.')
            {
                isFloat = true;
                Step();
                while (_offset < _source.Length && char.IsAsciiDigit(_source[_offset])) Step();
            }
        }
        if (_offset < _source.Length && (_source[_offset] == 'e' || _source[_offset] == 'E'))
        {
            int save = _offset;
            int look = _offset + 1;
            if (look < _source.Length && (_source[look] == '+' || _source[look] == '-')) look++;
            if (look < _source.Length && char.IsAsciiDigit(_source[look]))
            {
                isFloat = true;
                while (look < _source.Length && char.IsAsciiDigit(_source[look])) look++;
                while (_offset < look) Step();
            }
            else
            {
                _offset = save;
            }
        }
        Emit(PineTokenKind.Number, start, sl, sc);
    }

    private void ScanString()
    {
        int start = _offset, sl = _line, sc = _col;
        char quote = _source[_offset];
        Step();
        while (_offset < _source.Length)
        {
            char c = _source[_offset];
            if (c == '\\')
            {
                Step();
                if (_offset < _source.Length)
                {
                    if (_source[_offset] == '\r' || _source[_offset] == '\n') ConsumeNewline();
                    else Step();
                }
                continue;
            }
            if (c == quote)
            {
                Step();
                Emit(PineTokenKind.String, start, sl, sc);
                return;
            }
            if (c == '\r' || c == '\n')
            {
                ConsumeNewline();
                continue;
            }
            Step();
        }
        var span = SpanFrom(start, sl, sc, _offset);
        AddDiagnostic(PineDiagnosticCodes.UnclosedString, "This opening quote is never closed.", span);
        Emit(PineTokenKind.String, start, sl, sc);
    }

    private void ScanColour()
    {
        int start = _offset, sl = _line, sc = _col;
        Step();
        while (_offset < _source.Length)
        {
            char c = _source[_offset];
            if (IsAsciiAlphaNumeric(c) || c == '_') Step();
            else break;
        }
        string text = _source.Substring(start, _offset - start);
        bool validLength = text.Length == 7 || text.Length == 9;
        bool allHex = true;
        for (int i = 1; i < text.Length; i++)
        {
            if (!Uri.IsHexDigit(text[i])) allHex = false;
        }
        if (validLength && allHex)
        {
            Emit(PineTokenKind.Colour, start, sl, sc, text);
        }
        else
        {
            var span = SpanFrom(start, sl, sc, _offset);
            AddDiagnostic(PineDiagnosticCodes.BadColour,
                "A colour is a hash sign followed by 6 or 8 digits or letters A to F.", span);
            _raw.Add(new PineToken(PineTokenKind.Invalid, text, span));
        }
    }

    private static bool IsAsciiAlphaNumeric(char c) =>
        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9');

    private void ScanComment()
    {
        int start = _offset, sl = _line, sc = _col;
        while (_offset < _source.Length && _source[_offset] != '\r' && _source[_offset] != '\n')
            Step();
        string text = _source.Substring(start, _offset - start);
        var span = SpanFrom(start, sl, sc, _offset);
        // TradingView reads "// @version=6" (its own published libraries are written that
        // way) the same as "//@version=6", so spaces after the slashes are skipped.
        int at = 2;
        while (at < text.Length && text[at] is ' ' or '\t') at++;
        if (at < text.Length && text[at] == '@')
        {
            int p = at + 1;
            int nameStart = p;
            while (p < text.Length && (IsNameContinue(text[p]) || text[p] == '-')) p++;
            if (p > nameStart)
            {
                string name = text[nameStart..p];
                string rest = text[p..];
                if (rest.StartsWith('=')) rest = rest[1..];
                rest = rest.Trim();
                _annotations.Add(new PineAnnotation(name, rest, span));
                return;
            }
        }
        _comments.Add(new PineComment(text, span));
    }

    private void ScanOperator()
    {
        int start = _offset, sl = _line, sc = _col;
        char c = _source[_offset];
        char n = Peek(1);
        PineTokenKind? kind = null;
        int length = 1;
        switch (c)
        {
            case ':': kind = n == '=' ? PineTokenKind.Reassign : PineTokenKind.Colon; length = n == '=' ? 2 : 1; break;
            case '=': if (n == '=') { kind = PineTokenKind.Equal; length = 2; } else if (n == '>') { kind = PineTokenKind.Arrow; length = 2; } else kind = PineTokenKind.Assign; break;
            case '!': if (n == '=') { kind = PineTokenKind.NotEqual; length = 2; } break;
            case '<': kind = n == '=' ? PineTokenKind.LessEqual : PineTokenKind.Less; length = n == '=' ? 2 : 1; break;
            case '>': kind = n == '=' ? PineTokenKind.GreaterEqual : PineTokenKind.Greater; length = n == '=' ? 2 : 1; break;
            case '+': kind = n == '=' ? PineTokenKind.PlusEqual : PineTokenKind.Plus; length = n == '=' ? 2 : 1; break;
            case '-': kind = n == '=' ? PineTokenKind.MinusEqual : PineTokenKind.Minus; length = n == '=' ? 2 : 1; break;
            case '*': kind = n == '=' ? PineTokenKind.StarEqual : PineTokenKind.Star; length = n == '=' ? 2 : 1; break;
            case '/': kind = n == '=' ? PineTokenKind.SlashEqual : PineTokenKind.Slash; length = n == '=' ? 2 : 1; break;
            case '%': kind = n == '=' ? PineTokenKind.PercentEqual : PineTokenKind.Percent; length = n == '=' ? 2 : 1; break;
            case '?': kind = PineTokenKind.Question; break;
            case '.': kind = PineTokenKind.Dot; break;
            case ',': kind = PineTokenKind.Comma; break;
            case '(': kind = PineTokenKind.LParen; break;
            case ')': kind = PineTokenKind.RParen; break;
            case '[': kind = PineTokenKind.LBracket; break;
            case ']': kind = PineTokenKind.RBracket; break;
        }
        if (kind is not null)
        {
            for (int i = 0; i < length; i++) Step();
            Emit(kind.Value, start, sl, sc);
            return;
        }
        Step();
        var span = SpanFrom(start, sl, sc, _offset);
        // A control character is named only by its code; any other non-ASCII character is shown and
        // coded, because some braille tables leave an accented letter blank.
        string desc = c < ' ' || c == '\x7F'
            ? $"U+{(int)c:X4}"
            : c > '\x7F' ? $"{c} (U+{(int)c:X4})" : c.ToString();
        AddDiagnostic(PineDiagnosticCodes.UnknownCharacter,
            $"The character {desc} is not used in Pine Script.", span);
        _raw.Add(new PineToken(PineTokenKind.Invalid, _source.Substring(start, _offset - start), span));
    }

    private void AddDiagnostic(string code, string message, SourceSpan span)
    {
        if (!_diagnosticLines.Add(span.Line)) return;
        _diagnostics.Add(new PineDiagnostic(code, message, span));
    }
}
