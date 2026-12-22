namespace AccessibleTrader.Core.PineScript.Syntax;

/// <summary>One stable code per kind of problem.</summary>
public static class PineDiagnosticCodes
{
    public const string MissingVersion = "PINE1001";
    public const string UnsupportedVersion = "PINE1002";
    public const string BadVersionLine = "PINE1003";
    public const string UnclosedParenthesis = "PINE1004";
    public const string UnclosedBracket = "PINE1005";
    public const string ExpectedValue = "PINE1006";
    public const string UnclosedString = "PINE1007";
    public const string BadColour = "PINE1008";
    public const string UnknownCharacter = "PINE1009";
    public const string MissingIfBody = "PINE1010";
    public const string MissingForBody = "PINE1011";
    public const string MissingWhileBody = "PINE1012";
    public const string MissingSwitchBody = "PINE1013";
    public const string MissingFunctionBody = "PINE1014";
    public const string MissingElseBody = "PINE1015";
    public const string InconsistentDedent = "PINE1016";
    public const string FirstStatementIndented = "PINE1017";
    public const string TooDeep = "PINE1018";
    public const string UnexpectedToken = "PINE1019";
    public const string ExpectedName = "PINE1020";
    public const string ExpectedType = "PINE1021";
    public const string ExpectedClosing = "PINE1022";
    public const string ExpectedArrow = "PINE1023";
    public const string InvalidAssignmentTarget = "PINE1024";
    public const string InvalidImport = "PINE1025";
    public const string MissingBlock = "PINE1026";
    public const string UnexpectedAfterStatement = "PINE1027";
    public const string ExpectedEndOfStatement = "PINE1028";
}
