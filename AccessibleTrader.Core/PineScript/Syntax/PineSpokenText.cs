namespace AccessibleTrader.Core.PineScript.Syntax;

/// <summary>
/// How a token is named inside a diagnostic. Diagnostics are heard through a screen reader, and at the
/// default punctuation level most readers say nothing for a bare , . ( ) [ ] or :, so "but found ," is
/// heard as "but found". Punctuation and operators are therefore named in words; short keywords that
/// sound like other words (to, by, in, or) get "the word" in front; everything else is quoted as written.
/// </summary>
internal static class PineSpokenText
{
    /// <summary>The token after "but found": "a comma", "the end of the line", "the word by", "close".</summary>
    public static string Found(PineToken token) => token.Kind switch
    {
        PineTokenKind.Eof => "the end of the script",
        PineTokenKind.Newline or PineTokenKind.Indent or PineTokenKind.Dedent => "the end of the line",
        _ when SymbolName(token.Kind) is { } name => WithArticle(name),
        _ => Word(token),
    };

    /// <summary>The token after "after": "the plus sign", "the word to", "switch".</summary>
    public static string After(PineToken token) =>
        SymbolName(token.Kind) is { } name ? "the " + name : Word(token);

    /// <summary>"a comma", "an equals sign".</summary>
    public static string WithArticle(string name) =>
        ("aeiou".Contains(name[0]) ? "an " : "a ") + name;

    private static string Word(PineToken token)
    {
        // A keyword or a one-letter name of up to three letters is easy to mishear on its own
        // ("to" as two, "by" as buy, "x" as ex), so it is introduced as a word.
        bool isWord = token.Text.Length > 0 && token.Text.All(c => char.IsAsciiLetter(c));
        return isWord && token.Text.Length <= 3 && (token.Kind != PineTokenKind.Name || token.Text.Length == 1)
            ? "the word " + token.Text
            : token.Text;
    }

    /// <summary>The spoken name of a punctuation or operator token, or null for anything else.</summary>
    public static string? SymbolName(PineTokenKind kind) => kind switch
    {
        PineTokenKind.Plus => "plus sign",
        PineTokenKind.Minus => "minus sign",
        PineTokenKind.Star => "asterisk",
        PineTokenKind.Slash => "slash",
        PineTokenKind.Percent => "percent sign",
        PineTokenKind.Assign => "equals sign",
        PineTokenKind.Reassign => "colon-equals sign",
        PineTokenKind.Equal => "double equals sign",
        PineTokenKind.NotEqual => "not-equals sign",
        PineTokenKind.Less => "less-than sign",
        PineTokenKind.Greater => "greater-than sign",
        PineTokenKind.LessEqual => "less-than-or-equal sign",
        PineTokenKind.GreaterEqual => "greater-than-or-equal sign",
        PineTokenKind.PlusEqual => "plus-equals sign",
        PineTokenKind.MinusEqual => "minus-equals sign",
        PineTokenKind.StarEqual => "times-equals sign",
        PineTokenKind.SlashEqual => "divide-equals sign",
        PineTokenKind.PercentEqual => "percent-equals sign",
        PineTokenKind.Arrow => "arrow (=>)",
        PineTokenKind.Question => "question mark",
        PineTokenKind.Colon => "colon",
        PineTokenKind.Dot => "dot",
        PineTokenKind.Comma => "comma",
        PineTokenKind.LParen => "opening parenthesis",
        PineTokenKind.RParen => "closing parenthesis",
        PineTokenKind.LBracket => "opening bracket",
        PineTokenKind.RBracket => "closing bracket",
        _ => null,
    };
}
