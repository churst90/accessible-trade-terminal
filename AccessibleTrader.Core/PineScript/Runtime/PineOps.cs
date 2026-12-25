using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static class PineOps
{
    public const double ComparisonTolerance = 1e-10;

    public static PineTypeKind KindOf(PineValueType? type) =>
        type?.Kind ?? PineTypeKind.Any;

    public static PineValue Default(PineValueType? type, int version)
    {
        if (type is null) return PineValue.Na;
        switch (type.Kind)
        {
            case PineTypeKind.Bool:
                return version == 6 ? PineValue.BoolValue(false) : PineValue.NaBool;
            case PineTypeKind.Int:
            case PineTypeKind.Float:
            case PineTypeKind.Color:
            case PineTypeKind.Na:
                return PineValue.Na;
            case PineTypeKind.String:
                return PineValue.StringValue(null);
            case PineTypeKind.Tuple:
                return PineValue.ReferenceValue(null);
            default:
                return PineValue.Na;
        }
    }

    public static bool IsNa(PineValue value, PineTypeKind kind)
    {
        switch (kind)
        {
            case PineTypeKind.String:
            case PineTypeKind.Array:
            case PineTypeKind.Matrix:
            case PineTypeKind.Map:
            case PineTypeKind.User:
            case PineTypeKind.Tuple:
            case PineTypeKind.Enum:
            case PineTypeKind.AnyEnum:
            case PineTypeKind.Unique:
                return value.Reference is null;
            case PineTypeKind.Reference:
                // A deleted drawing, or one dropped over the script's limit, reads as na (TradingView, probe d4).
                return value.Reference is null or PineDrawing { IsDeleted: true };
            case PineTypeKind.Na:
                return true;
            case PineTypeKind.Any:
            case PineTypeKind.Error:
                return double.IsNaN(value.Number);
            default:
                return double.IsNaN(value.Number);
        }
    }

    public static bool IsNa(PineValue value, PineValueType? type) =>
        IsNa(value, KindOf(type));

    public static bool Truthy(PineValue value) =>
        !double.IsNaN(value.Number) && value.Number != 0;

    public static PineValue Add(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        if (KindOf(typeA) == PineTypeKind.String || KindOf(typeB) == PineTypeKind.String)
        {
            string left = a.AsString ?? string.Empty;
            string right = b.AsString ?? string.Empty;
            return PineValue.StringValue(left + right);
        }
        if (IsNa(a, KindOf(typeA)) || IsNa(b, KindOf(typeB))) return PineValue.Na;
        return PineValue.NumberValue(a.Number + b.Number);
    }

    public static PineValue Subtract(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        if (IsNa(a, KindOf(typeA)) || IsNa(b, KindOf(typeB))) return PineValue.Na;
        return PineValue.NumberValue(a.Number - b.Number);
    }

    public static PineValue Multiply(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        if (IsNa(a, KindOf(typeA)) || IsNa(b, KindOf(typeB))) return PineValue.Na;
        return PineValue.NumberValue(a.Number * b.Number);
    }

    public static PineValue Divide(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB, int version)
    {
        if (IsNa(a, KindOf(typeA)) || IsNa(b, KindOf(typeB))) return PineValue.Na;
        if (b.Number == 0) return PineValue.Na;
        if (version == 5 && IsConstInt(typeA) && IsConstInt(typeB))
            return PineValue.NumberValue(Math.Truncate(a.Number / b.Number));
        return PineValue.NumberValue(a.Number / b.Number);
    }

    public static PineValue Modulo(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        if (IsNa(a, KindOf(typeA)) || IsNa(b, KindOf(typeB))) return PineValue.Na;
        if (b.Number == 0) return PineValue.Na;
        return PineValue.NumberValue(a.Number % b.Number);
    }

    public static PineValue Negate(PineValue a, PineValueType? typeA)
    {
        if (IsNa(a, KindOf(typeA))) return PineValue.Na;
        return PineValue.NumberValue(-a.Number);
    }

    public static bool IsConstInt(PineValueType? type) =>
        type is not null && type.Kind == PineTypeKind.Int && type.Qualifier == PineQualifier.Const;

    public static PineValue TruncateToInt(PineValue value, PineValueType? type)
    {
        if (IsNa(value, KindOf(type))) return PineValue.Na;
        return PineValue.NumberValue(Math.Truncate(value.Number));
    }

    public static PineValue ToFloat(PineValue value, PineValueType? type)
    {
        if (IsNa(value, KindOf(type))) return PineValue.Na;
        return PineValue.NumberValue(value.Number);
    }

    public static PineValue ToBool(PineValue value, PineValueType? type, int version)
    {
        if (KindOf(type) == PineTypeKind.Bool)
        {
            if (IsNa(value, PineTypeKind.Bool))
                return version == 6 ? PineValue.BoolValue(false) : PineValue.NaBool;
            return PineValue.BoolValue(value.Number != 0);
        }
        return PineValue.BoolValue(Truthy(value));
    }

    public static bool Equal(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        var kindA = KindOf(typeA);
        var kindB = KindOf(typeB);
        if (kindA == PineTypeKind.String || kindB == PineTypeKind.String)
        {
            string left = a.AsString ?? string.Empty;
            string right = b.AsString ?? string.Empty;
            return string.Equals(left, right, StringComparison.Ordinal);
        }
        if (IsNa(a, kindA) || IsNa(b, kindB)) return false;
        if (kindA == PineTypeKind.Bool || kindB == PineTypeKind.Bool ||
            kindA == PineTypeKind.Color || kindB == PineTypeKind.Color)
            return a.Number == b.Number;
        if (IsReferenceKind(kindA) || IsReferenceKind(kindB))
            return ReferenceEquals(a.Reference, b.Reference);
        return Math.Abs(a.Number - b.Number) <= ComparisonTolerance;
    }

    public static bool NotEqual(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        var kindA = KindOf(typeA);
        var kindB = KindOf(typeB);
        if (kindA == PineTypeKind.String || kindB == PineTypeKind.String)
        {
            string left = a.AsString ?? string.Empty;
            string right = b.AsString ?? string.Empty;
            return !string.Equals(left, right, StringComparison.Ordinal);
        }
        if (IsNa(a, kindA) || IsNa(b, kindB)) return false;
        if (kindA == PineTypeKind.Bool || kindB == PineTypeKind.Bool ||
            kindA == PineTypeKind.Color || kindB == PineTypeKind.Color)
            return a.Number != b.Number;
        if (IsReferenceKind(kindA) || IsReferenceKind(kindB))
            return !ReferenceEquals(a.Reference, b.Reference);
        return Math.Abs(a.Number - b.Number) > ComparisonTolerance;
    }

    public static bool LessThan(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        var kindA = KindOf(typeA);
        var kindB = KindOf(typeB);
        if (kindA == PineTypeKind.String || kindB == PineTypeKind.String)
            return string.CompareOrdinal(a.AsString ?? string.Empty, b.AsString ?? string.Empty) < 0;
        if (IsNa(a, kindA) || IsNa(b, kindB)) return false;
        if (kindA == PineTypeKind.Bool || kindB == PineTypeKind.Bool ||
            kindA == PineTypeKind.Color || kindB == PineTypeKind.Color)
            return a.Number < b.Number;
        return b.Number - a.Number > ComparisonTolerance;
    }

    public static bool GreaterThan(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        var kindA = KindOf(typeA);
        var kindB = KindOf(typeB);
        if (kindA == PineTypeKind.String || kindB == PineTypeKind.String)
            return string.CompareOrdinal(a.AsString ?? string.Empty, b.AsString ?? string.Empty) > 0;
        if (IsNa(a, kindA) || IsNa(b, kindB)) return false;
        if (kindA == PineTypeKind.Bool || kindB == PineTypeKind.Bool ||
            kindA == PineTypeKind.Color || kindB == PineTypeKind.Color)
            return a.Number > b.Number;
        return a.Number - b.Number > ComparisonTolerance;
    }

    public static bool LessOrEqual(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        var kindA = KindOf(typeA);
        var kindB = KindOf(typeB);
        if (kindA == PineTypeKind.String || kindB == PineTypeKind.String)
            return string.CompareOrdinal(a.AsString ?? string.Empty, b.AsString ?? string.Empty) <= 0;
        if (IsNa(a, kindA) || IsNa(b, kindB)) return false;
        if (kindA == PineTypeKind.Bool || kindB == PineTypeKind.Bool ||
            kindA == PineTypeKind.Color || kindB == PineTypeKind.Color)
            return a.Number <= b.Number;
        return a.Number - b.Number <= ComparisonTolerance;
    }

    public static bool GreaterOrEqual(PineValue a, PineValue b, PineValueType? typeA, PineValueType? typeB)
    {
        var kindA = KindOf(typeA);
        var kindB = KindOf(typeB);
        if (kindA == PineTypeKind.String || kindB == PineTypeKind.String)
            return string.CompareOrdinal(a.AsString ?? string.Empty, b.AsString ?? string.Empty) >= 0;
        if (IsNa(a, kindA) || IsNa(b, kindB)) return false;
        if (kindA == PineTypeKind.Bool || kindB == PineTypeKind.Bool ||
            kindA == PineTypeKind.Color || kindB == PineTypeKind.Color)
            return a.Number >= b.Number;
        return b.Number - a.Number <= ComparisonTolerance;
    }

    private static bool IsReferenceKind(PineTypeKind kind) => kind is
        PineTypeKind.Array or PineTypeKind.Matrix or PineTypeKind.Map or PineTypeKind.User
        or PineTypeKind.Reference or PineTypeKind.Tuple or PineTypeKind.Enum or PineTypeKind.Unique;

    public static PineValue Round(double value, int precision)
    {
        if (double.IsNaN(value)) return PineValue.Na;
        double scale = Math.Pow(10, precision);
        return PineValue.NumberValue(Math.Round(value * scale, MidpointRounding.AwayFromZero) / scale);
    }
}
