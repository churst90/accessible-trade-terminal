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

    /// <summary>A name is not declared above or built in.</summary>
    public const string UnknownName = "PINE2001";
    /// <summary>A call names something that is not a function.</summary>
    public const string UnknownFunction = "PINE2002";
    /// <summary>A field, enum member or method does not exist on the value's type.</summary>
    public const string UnknownMember = "PINE2003";
    /// <summary>A name is declared twice in one scope.</summary>
    public const string AlreadyDeclared = "PINE2004";
    /// <summary>An assignment changes a name that was never declared.</summary>
    public const string NotDeclared = "PINE2005";
    /// <summary>An argument has the wrong type.</summary>
    public const string ArgumentType = "PINE2006";
    /// <summary>An argument's qualifier is too strong.</summary>
    public const string ArgumentQualifier = "PINE2007";
    /// <summary>A required parameter is not given.</summary>
    public const string MissingArgument = "PINE2008";
    /// <summary>More positional arguments are given than the function takes.</summary>
    public const string TooManyArguments = "PINE2009";
    /// <summary>A named argument is not a parameter of the function.</summary>
    public const string UnknownArgument = "PINE2010";
    /// <summary>The same parameter is given twice in version 6.</summary>
    public const string DuplicateArgument = "PINE2011";
    /// <summary>Several overloads exist and none fits the arguments.</summary>
    public const string NoMatchingForm = "PINE2012";
    /// <summary>An operator is applied to types it does not take.</summary>
    public const string OperatorTypes = "PINE2013";
    /// <summary>A condition or logical operand is not true or false in version 6.</summary>
    public const string NeedsBool = "PINE2014";
    /// <summary>A function calls itself.</summary>
    public const string Recursion = "PINE2015";
    /// <summary>A function, type or enum is declared inside a block or function.</summary>
    public const string FunctionNotGlobal = "PINE2016";
    /// <summary>A declaration or assignment gives a value of another type.</summary>
    public const string ValueType = "PINE2017";
    /// <summary>A variable set to na has no type written before its name.</summary>
    public const string NaNeedsType = "PINE2018";
    /// <summary>Version 6 does not allow na for a true or false value.</summary>
    public const string BoolNotNa = "PINE2019";
    /// <summary>Version 6 does not allow history on a literal or built-in constant.</summary>
    public const string HistoryOnConstant = "PINE2020";
    /// <summary>Version 6 does not allow history directly on a user-type field.</summary>
    public const string HistoryOnField = "PINE2021";
    /// <summary>An argument was removed in version 6.</summary>
    public const string RemovedArgument = "PINE2022";
    /// <summary>A tuple declaration or use does not match the tuple's size.</summary>
    public const string TupleMismatch = "PINE2023";
    /// <summary>break or continue is used outside a loop.</summary>
    public const string LoopOnly = "PINE2024";
    /// <summary>The branches of an if, switch or ternary give types that cannot be joined.</summary>
    public const string BranchTypes = "PINE2025";
    /// <summary>A call that gives no value is used as a value.</summary>
    public const string NoValue = "PINE2026";
    /// <summary>A variable is called as a function, or a function is used as a value.</summary>
    public const string WrongKind = "PINE2027";
    /// <summary>A type name does not exist.</summary>
    public const string UnknownType = "PINE2028";
    /// <summary>A built-in exists only in the other Pine version.</summary>
    public const string VersionOnly = "PINE2029";
    /// <summary>A built-in variable is changed.</summary>
    public const string ReadOnly = "PINE2030";
    /// <summary>A script that is not a library uses export.</summary>
    public const string ExportOutsideLibrary = "PINE2031";
    /// <summary>The script has no indicator, strategy or library declaration.</summary>
    public const string MissingDeclaration = "PINE2032";
    /// <summary>A script has a second declaration call.</summary>
    public const string SecondDeclaration = "PINE2033";
    /// <summary>A request call is inside a block when requests are not dynamic.</summary>
    public const string RequestInBlock = "PINE2034";
    /// <summary>A function that can only be called at the top level is inside a block.</summary>
    public const string GlobalOnly = "PINE2035";
    /// <summary>A function changes a global variable.</summary>
    public const string GlobalChangedInFunction = "PINE2036";
    /// <summary>A strategy function is called in an indicator.</summary>
    public const string StrategyOnly = "PINE2037";
    /// <summary>History is used on a map or matrix, which TradingView refuses.</summary>
    public const string HistoryOnCollection = "PINE2038";
    /// <summary>An import names a library that is not in the user's library list.</summary>
    public const string LibraryNotFound = "PINE2039";
    /// <summary>An imported library cannot be used: it does not check, is not a library, or is imported twice.</summary>
    public const string LibraryProblem = "PINE2040";
    /// <summary>A library breaks one of TradingView's rules for libraries.</summary>
    public const string LibraryRule = "PINE2041";
}
