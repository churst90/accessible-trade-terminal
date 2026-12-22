namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed record PineBuiltinCorrection(
    string Function,
    string? Parameter,
    bool MakeOptional = false,
    string? NewType = null,
    string? NewReturns = null,
    string? Reason = null);

/// <summary>
/// Corrections to the generated catalogue, applied when it loads. The JSON is never edited.
/// </summary>
internal static class PineBuiltinCorrections
{
    public static readonly IReadOnlyList<PineBuiltinCorrection> All = new[]
    {
        new PineBuiltinCorrection("plotshape", "series", NewType: "series bool",
            Reason: "15-argument-number-for-bool.pine: in version 6 a number is not a bool condition"),
    };
}
