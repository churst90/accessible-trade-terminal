namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    internal static bool IsSupportedTaVariable(string name) => false;
    internal static PineEval BuildTaVariable(string name, LowerScope scope) => _ => PineValue.Na;
}
