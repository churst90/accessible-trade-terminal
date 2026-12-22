using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal readonly record struct PineDecimalDigits(bool Negative, string Digits, int Exp10)
{
    public static PineDecimalDigits FromDouble(double value)
    {
        if (value == 0 || double.IsNaN(value) || double.IsInfinity(value))
            return new PineDecimalDigits(false, "0", 0);
        bool negative = value < 0;
        double abs = Math.Abs(value);
        string text = abs.ToString("R", CultureInfo.InvariantCulture);
        int exponent = 0;
        int e = text.IndexOfAny(new[] { 'E', 'e' });
        if (e >= 0)
        {
            exponent = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture);
            text = text[..e];
        }
        int dot = text.IndexOf('.');
        string intPart = dot >= 0 ? text[..dot] : text;
        string fracPart = dot >= 0 ? text[(dot + 1)..] : string.Empty;
        string digits = intPart + fracPart;
        int exp10 = exponent - fracPart.Length;
        int first = 0;
        while (first < digits.Length - 1 && digits[first] == '0') first++;
        digits = digits[first..];
        if (digits.Trim('0').Length == 0)
            return new PineDecimalDigits(false, "0", 0);
        return new PineDecimalDigits(negative, digits, exp10);
    }

    public (bool Negative, string ScaledDigits) Round(int decimals)
    {
        int shift = Exp10 + decimals;
        string result;
        if (shift >= 0)
        {
            result = Digits + new string('0', shift);
        }
        else
        {
            int drop = -shift;
            if (drop > Digits.Length)
            {
                result = "0";
            }
            else if (drop == Digits.Length)
            {
                result = Digits[0] >= '5' ? "1" : "0";
            }
            else
            {
                string kept = Digits[..^drop];
                char next = Digits[^drop];
                result = next >= '5' ? Increment(kept) : kept;
            }
        }
        result = result.TrimStart('0');
        if (result.Length == 0) result = "0";
        bool allZero = result.Trim('0').Length == 0;
        return (Negative, result == "0" ? "0" : result);
    }

    private static string Increment(string digits)
    {
        var chars = digits.ToCharArray();
        int i = chars.Length - 1;
        while (i >= 0)
        {
            if (chars[i] < '9') { chars[i]++; return new string(chars); }
            chars[i] = '0';
            i--;
        }
        return "1" + new string(chars);
    }

    public static string Fixed(PineDecimalDigits value, int maxDecimals, int minDecimals,
        bool grouping, bool integerMinZero, bool alwaysSignIfNegative)
    {
        var (negative, scaled) = value.Round(maxDecimals);
        string intPart, fracPart;
        if (maxDecimals == 0)
        {
            intPart = scaled;
            fracPart = string.Empty;
        }
        else
        {
            if (scaled.Length <= maxDecimals)
                scaled = new string('0', maxDecimals - scaled.Length + 1) + scaled;
            intPart = scaled[..^maxDecimals];
            fracPart = scaled[^maxDecimals..];
            intPart = intPart.TrimStart('0');
            int trim = fracPart.Length;
            while (trim > minDecimals && fracPart[trim - 1] == '0') trim--;
            fracPart = fracPart[..trim];
        }
        if (intPart.Length < (integerMinZero ? 1 : 0) && integerMinZero)
            intPart = intPart.PadLeft(1, '0');
        if (grouping && intPart.Length > 0)
            intPart = Group(intPart);
        string text;
        if (fracPart.Length > 0) text = intPart + "." + fracPart;
        else text = intPart.Length > 0 ? intPart : "0";
        if (negative && (alwaysSignIfNegative || text.Trim('0', '.').Length > 0)) text = "-" + text;
        return text;
    }

    private static string Group(string digits)
    {
        var sb = new System.Text.StringBuilder();
        int first = digits.Length % 3;
        if (first == 0) first = 3;
        sb.Append(digits.AsSpan(0, first));
        for (int i = first; i < digits.Length; i += 3)
        {
            sb.Append(',');
            sb.Append(digits.AsSpan(i, 3));
        }
        return sb.ToString();
    }
}

internal static class PineNumberFormat
{
    public static string Default(double value, bool integer)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsPositiveInfinity(value)) return "Inf";
        if (!integer && Math.Abs(value) >= 4.5e15 && Math.Abs(value) <= 9.2e18)
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        if (double.IsNegativeInfinity(value)) return "-Inf";
        var digits = PineDecimalDigits.FromDouble(value);
        if (integer) return PineDecimalDigits.Fixed(digits, 0, 0, false, true, false);
        return PineDecimalDigits.Fixed(digits, 10, 0, false, true, false);
    }

    public static string Pattern(double value, string pattern)
    {
        if (double.IsNaN(value)) return "NaN";
        int semi = pattern.IndexOf(';');
        string positivePattern = semi >= 0 ? pattern[..semi] : pattern;
        string negativePattern = semi >= 0 ? pattern[(semi + 1)..] : "-" + positivePattern;
        bool negative = value < 0 || (value == 0 && double.IsNegative(value));
        string chosen = negative ? negativePattern : positivePattern;
        string bodyPattern = chosen.StartsWith("-", StringComparison.Ordinal) ? chosen[1..] : chosen;
        int dot = bodyPattern.IndexOf('.');
        string intPattern = dot >= 0 ? bodyPattern[..dot] : bodyPattern;
        string fracPattern = dot >= 0 ? bodyPattern[(dot + 1)..] : string.Empty;
        int minInt = intPattern.Count(c => c == '0');
        bool grouping = intPattern.Contains(',');
        int minFrac = fracPattern.Count(c => c == '0');
        int maxFrac = fracPattern.Count(c => c == '0' || c == '#');
        var digits = PineDecimalDigits.FromDouble(Math.Abs(value));
        bool roundedZero = digits.Round(maxFrac).ScaledDigits.Trim('0').Length == 0;
        string body = PineDecimalDigits.Fixed(digits, maxFrac, minFrac, grouping, minInt > 0, false);
        if (minInt == 0 && !grouping && !roundedZero && body.StartsWith(".", StringComparison.Ordinal))
            body = "0" + body;
        if (negative && !roundedZero) return "-" + body;
        return body;
    }

    public static string Percent(double value)
    {
        if (double.IsNaN(value)) return "NaN%";
        var digits = PineDecimalDigits.FromDouble(value);
        return PineDecimalDigits.Fixed(digits, 2, 2, false, true, false) + "%";
    }

    public static string Volume(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        double abs = Math.Abs(value);
        double scaled = abs;
        string suffix = string.Empty;
        if (abs >= 1e9) { scaled = abs / 1e9; suffix = "B"; }
        else if (abs >= 1e6) { scaled = abs / 1e6; suffix = "M"; }
        else if (abs >= 1e3) { scaled = abs / 1e3; suffix = "K"; }
        var digits = PineDecimalDigits.FromDouble(value < 0 ? -scaled : scaled);
        string number = suffix.Length == 0
            ? PineDecimalDigits.Fixed(digits, 0, 0, false, true, false)
            : PineDecimalDigits.Fixed(digits, 3, 0, false, true, false);
        return number + suffix;
    }

    public static string Mintick(double value, double mintick)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsNaN(mintick) || mintick <= 0 || double.IsInfinity(mintick))
            return Default(value, false);
        double units = Math.Round(Math.Abs(value) / mintick, MidpointRounding.AwayFromZero);
        double rounded = units * mintick;
        if (value < 0) rounded = -rounded;
        int decimals = Math.Max(0, -PineDecimalDigits.FromDouble(mintick).Exp10);
        var digits = PineDecimalDigits.FromDouble(rounded);
        return PineDecimalDigits.Fixed(digits, decimals, decimals, false, true, false);
    }
}
