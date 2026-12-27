using System.Globalization;
using System.Text;
using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal static class PineMessageFormat
{
    public static PineValue Format(in PineCallContext ctx, PineValue[] args)
    {
        if (args.Length == 0 || args[0].IsMissing || args[0].AsString is null) return PineValue.Na;
        string format = args[0].AsString;
        var sb = new StringBuilder();
        int i = 0;
        while (i < format.Length)
        {
            char c = format[i];
            if (c == '\'')
            {
                if (i + 1 < format.Length && format[i + 1] == '\'')
                {
                    sb.Append('\''); i += 2; continue;
                }
                i++;
                while (i < format.Length)
                {
                    if (format[i] == '\'')
                    {
                        if (i + 1 < format.Length && format[i + 1] == '\'')
                        {
                            sb.Append('\''); i += 2; continue;
                        }
                        i++; break;
                    }
                    sb.Append(format[i++]);
                }
                continue;
            }
            if (c == '{')
            {
                if (i + 1 < format.Length && format[i + 1] == '{')
                {
                    sb.Append('{'); i += 2; continue;
                }
                int close = format.IndexOf('}', i + 1);
                if (close < 0) { sb.Append(format[i..]); break; }
                string spec = format[(i + 1)..close];
                i = close + 1;
                sb.Append(FormatArgument(ctx, args, spec));
                PineText.Check(sb.Length);
                continue;
            }
            if (c == '}')
            {
                if (i + 1 < format.Length && format[i + 1] == '}') { sb.Append('}'); i += 2; continue; }
            }
            sb.Append(c); i++;
        }
        return PineValue.StringValue(sb.ToString());
    }

    private static string FormatArgument(in PineCallContext ctx, PineValue[] args, string spec)
    {
        string[] pieces = spec.Split(',', 3);
        if (!int.TryParse(pieces[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ||
            index < 0)
            return "{" + spec + "}";
        int argIndex = index + 1;
        if (argIndex >= args.Length || args[argIndex].IsMissing) return "NaN";
        var value = args[argIndex];
        var kind = argIndex < ctx.ArgumentTypes.Length
            ? PineOps.KindOf(ctx.ArgumentTypes[argIndex]) : PineTypeKind.Float;
        if (pieces.Length == 1)
            return DefaultText(kind, value);
        string type = pieces[1].Trim();
        string style = pieces.Length > 2 ? pieces[2] : string.Empty;
        if (type == "number")
            return NumberText(kind, value, style);
        if (type == "integer")
            return NumberText(kind, value, "integer");
        return DefaultText(kind, value);
    }

    private static string DefaultText(PineTypeKind kind, PineValue value)
    {
        if (kind == PineTypeKind.String)
            return value.AsString ?? "NaN";
        if (kind == PineTypeKind.Bool)
            return double.IsNaN(value.Number) ? "NaN" : value.Number != 0 ? "true" : "false";
        if (kind is PineTypeKind.Enum or PineTypeKind.AnyEnum)
            return value.Reference is PineEnumValue e ? e.Title : "NaN";
        if (kind is PineTypeKind.Array or PineTypeKind.Matrix)
            return "[]";
        if (double.IsNaN(value.Number)) return "NaN";
        var digits = PineDecimalDigits.FromDouble(value.Number);
        return PineDecimalDigits.Fixed(digits, 3, 0, true, true, false);
    }

    private static string NumberText(PineTypeKind kind, PineValue value, string style)
    {
        if (kind == PineTypeKind.String) return value.AsString ?? "NaN";
        double number = value.Number;
        if (double.IsNaN(number)) return "NaN";
        if (kind == PineTypeKind.Int) number = Math.Truncate(number);
        if (style.Length == 0) return DefaultText(kind, value);
        if (style == "integer")
        {
            var digits = PineDecimalDigits.FromDouble(number);
            return PineDecimalDigits.Fixed(digits, 0, 0, true, true, true);
        }
        if (style == "percent")
        {
            double percent = number * 100.0;
            bool negative = percent < 0 || (percent == 0 && double.IsNegative(percent));
            var rounded = PineDecimalDigits.FromDouble(Math.Abs(percent));
            string body = PineDecimalDigits.Fixed(negative ? PineDecimalDigits.FromDouble(-Math.Abs(percent))
                : rounded, 0, 0, true, true, true);
            return body + "%";
        }
        return PineNumberFormat.Pattern(number, style);
    }
}
