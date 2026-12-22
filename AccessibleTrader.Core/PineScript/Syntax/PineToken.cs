namespace AccessibleTrader.Core.PineScript.Syntax;

public enum PineTokenKind
{
    Invalid,
    Eof,
    Newline,
    Indent,
    Dedent,

    Name,
    Number,
    String,
    Colour,

    And,
    Or,
    Not,
    If,
    Else,
    Switch,
    For,
    To,
    By,
    In,
    While,
    Break,
    Continue,
    Var,
    Varip,
    Import,
    Export,
    As,
    True,
    False,

    Plus,
    Minus,
    Star,
    Slash,
    Percent,
    Assign,
    Reassign,
    Equal,
    NotEqual,
    Less,
    Greater,
    LessEqual,
    GreaterEqual,
    PlusEqual,
    MinusEqual,
    StarEqual,
    SlashEqual,
    PercentEqual,
    Arrow,
    Question,
    Colon,
    Dot,
    Comma,
    LParen,
    RParen,
    LBracket,
    RBracket,
}

public sealed record PineToken(PineTokenKind Kind, string Text, SourceSpan Span);

public sealed record PineComment(string Text, SourceSpan Span);

public sealed record PineAnnotation(string Name, string Text, SourceSpan Span);

public sealed record PineDiagnostic(string Code, string Message, SourceSpan Span);
