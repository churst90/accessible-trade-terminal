using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

public readonly struct PineValue
{
    public PineValue(double number, object? reference = null)
    {
        Number = number;
        Reference = reference;
    }

    public double Number { get; }
    public object? Reference { get; }

    private static readonly object MissingMarker = new();
    private static readonly object NullStringMarker = new();

    public static readonly PineValue Na = new(double.NaN, null);
    public static readonly PineValue Missing = new(double.NaN, MissingMarker);
    public static readonly PineValue NaNString = new(0, NullStringMarker);

    public static PineValue NumberValue(double value) => new(value, null);
    public static PineValue IntValue(int value) => new(value, null);
    public static PineValue BoolValue(bool value) => new(value ? 1 : 0, null);
    public static PineValue NaBool => new(double.NaN, null);
    public static PineValue StringValue(string? value) =>
        value is { Length: > PineLimits.MaxTextLength } ? throw PineText.TooLong() : new(0, value);
    public static PineValue ReferenceValue(object? value) => new(0, value);
    public static PineValue ColourValue(uint argb) => new(argb, null);

    public bool IsMissing => ReferenceEquals(Reference, MissingMarker);
    public bool IsNaString => ReferenceEquals(Reference, NullStringMarker);

    public string? AsString => Reference as string;

    public override string ToString() =>
        double.IsNaN(Number) ? "na" : Number.ToString(CultureInfo.InvariantCulture);
}

internal static class PineText
{
    public static PineRuntimeException TooLong() => new(PineErrorCodes.TextTooLong,
        "The text would be longer than " + PineLimits.MaxTextLength.ToString("N0", CultureInfo.InvariantCulture) +
        " characters");

    // For a call that builds text a piece at a time: stops it as soon as the text passes the limit.
    public static void Check(long length)
    {
        if (length > PineLimits.MaxTextLength) throw TooLong();
    }
}
