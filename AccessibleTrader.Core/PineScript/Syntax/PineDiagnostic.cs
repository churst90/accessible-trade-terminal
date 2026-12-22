namespace AccessibleTrader.Core.PineScript.Syntax;

/// <summary>One stable code per kind of problem.</summary>
public static class PineDiagnosticCodes
{
    /// <summary>The script has no //@version annotation.</summary>
    public const string MissingVersion = "PINE1001";

    /// <summary>The //@version annotation names a version other than 5 or 6.</summary>
    public const string UnsupportedVersion = "PINE1002";

    /// <summary>The //@version annotation is not followed by a whole number.</summary>
    public const string BadVersionLine = "PINE1003";

    /// <summary>An opening parenthesis has no closing partner.</summary>
    public const string UnclosedParenthesis = "PINE1004";

    /// <summary>An opening bracket has no closing partner.</summary>
    public const string UnclosedBracket = "PINE1005";

    /// <summary>An operator or assignment has no value where a value is required.</summary>
    public const string ExpectedValue = "PINE1006";

    /// <summary>A string literal never reaches its closing quote.</summary>
    public const string UnclosedString = "PINE1007";

    /// <summary>A # literal is not 6 or 8 hexadecimal digits.</summary>
    public const string BadColour = "PINE1008";

    /// <summary>A character outside strings and comments is not part of Pine.</summary>
    public const string UnknownCharacter = "PINE1009";

    /// <summary>An if structure has no indented or inline body.</summary>
    public const string MissingIfBody = "PINE1010";

    /// <summary>A for structure has no indented or inline body.</summary>
    public const string MissingForBody = "PINE1011";

    /// <summary>A while structure has no indented or inline body.</summary>
    public const string MissingWhileBody = "PINE1012";

    /// <summary>A switch structure has no cases, or a case has no body.</summary>
    public const string MissingSwitchBody = "PINE1013";

    /// <summary>A function body after => is missing.</summary>
    public const string MissingFunctionBody = "PINE1014";

    /// <summary>An else branch has no indented or inline body.</summary>
    public const string MissingElseBody = "PINE1015";

    /// <summary>A line dedents to a width that matches no open block.</summary>
    public const string InconsistentDedent = "PINE1016";

    /// <summary>The first statement of the script is indented.</summary>
    public const string FirstStatementIndented = "PINE1017";

    /// <summary>An expression nests deeper than the parser allows.</summary>
    public const string TooDeep = "PINE1018";

    /// <summary>A token appears where the grammar does not allow it.</summary>
    public const string UnexpectedToken = "PINE1019";

    /// <summary>A name is required but a different token was found.</summary>
    public const string ExpectedName = "PINE1020";

    /// <summary>A type is required but a different token was found.</summary>
    public const string ExpectedType = "PINE1021";

    /// <summary>A closing delimiter or separator that the grammar requires is missing.</summary>
    public const string ExpectedClosing = "PINE1022";

    /// <summary>A function or switch case is missing its => arrow.</summary>
    public const string ExpectedArrow = "PINE1023";

    /// <summary>An assignment target is not a name, field or parenthesised target.</summary>
    public const string InvalidAssignmentTarget = "PINE1024";

    /// <summary>An import statement is not owner/library/version.</summary>
    public const string InvalidImport = "PINE1025";

    /// <summary>A type, enum or switch declaration has no indented body.</summary>
    public const string MissingBlock = "PINE1026";

    /// <summary>Extra text follows an otherwise complete statement or field.</summary>
    public const string UnexpectedAfterStatement = "PINE1027";

    /// <summary>A newline or end of script was required after a statement.</summary>
    public const string ExpectedEndOfStatement = "PINE1028";

    /// <summary>An else starts a line with no if at the same indentation above it.</summary>
    public const string ElseWithoutIf = "PINE1029";
}
