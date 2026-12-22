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
    public static PineValue StringValue(string? value) => new(0, value);
    public static PineValue ReferenceValue(object? value) => new(0, value);
    public static PineValue ColourValue(uint argb) => new(argb, null);

    public bool IsMissing => ReferenceEquals(Reference, MissingMarker);
    public bool IsNaString => ReferenceEquals(Reference, NullStringMarker);

    public string? AsString => Reference as string;

    public override string ToString() =>
        double.IsNaN(Number) ? "na" : Number.ToString(CultureInfo.InvariantCulture);
}
