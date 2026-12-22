using System.Globalization;
using System.Text.RegularExpressions;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.BlazorClient.Components;

/// <summary>
/// Pure formatting and validation rules for a Pine script's inputs (phase 6). Kept apart from
/// <see cref="PineInputList"/> so the component's render tree stays readable and every sentence
/// the user hears has one home.
/// </summary>
internal static class PineInputFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly Regex SessionPattern = new(
        @"^([01]\d|2[0-3])([0-5]\d)-([01]\d|2[0-3])([0-5]\d)(?::[1-7]{1,7})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex TimeframePattern = new(
        @"^(?:(\d+)([SDWM])|([SDWM])|(\d+))$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static readonly (string Value, string Label)[] SourceOptions =
    {
        ("open", "Open"),
        ("high", "High"),
        ("low", "Low"),
        ("close", "Close"),
        ("hl2", "High+Low average (hl2)"),
        ("hlc3", "High, low, close average (hlc3)"),
        ("ohlc4", "Open, high, low, close average (ohlc4)"),
        ("hlcc4", "High, low, close, close average (hlcc4)"),
        ("volume", "Volume"),
    };

    internal static readonly string[] StandardTimeframes =
    {
        "1", "3", "5", "15", "30", "45", "60", "120", "180", "240", "1D", "1W", "1M",
    };

    internal static bool UsesNumbers(IndicatorParameterMetadata meta) =>
        meta.DataType == typeof(int) || meta.DataType == typeof(double) || meta.DataType == typeof(bool);

    internal static bool IsWholeNumber(IndicatorParameterMetadata meta) =>
        meta.InputKind == "int" || meta.DataType == typeof(int);

    internal static double DefaultNumber(IndicatorParameterMetadata meta) => meta.DefaultValue switch
    {
        bool b => b ? 1 : 0,
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        string s => double.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : 0,
        _ => 0,
    };

    internal static bool DefaultBool(IndicatorParameterMetadata meta) => meta.DefaultValue switch
    {
        bool b => b,
        double d => d != 0,
        int i => i != 0,
        string s => bool.TryParse(s, out var b) ? b : false,
        _ => false,
    };

    internal static string DefaultText(IndicatorParameterMetadata meta)
    {
        if (meta.DefaultValue == null) return "";
        if (meta.DefaultValue is string s) return s;
        if (meta.DefaultValue is bool b) return b ? "true" : "false";
        if (meta.DefaultValue is IFormattable f) return f.ToString(null, Inv) ?? "";
        return meta.DefaultValue.ToString() ?? "";
    }

    internal static string FormatNumber(double value)
    {
        if (value == 0) value = 0; // no "-0"
        return value.ToString("0.###############", Inv);
    }

    internal static bool TryParseNumber(string? raw, out double value)
    {
        value = 0;
        if (raw == null) return false;
        if (!double.TryParse(raw.Trim(), NumberStyles.Float, Inv, out value)) return false;
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal static string? NumberError(IndicatorParameterMetadata meta, string? raw, bool whole)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "cannot be empty";
        if (!TryParseNumber(raw, out double v)) return "must be a number";
        if (whole && v != Math.Truncate(v)) return "must be a whole number";
        bool hasMin = meta.MinValue.HasValue;
        bool hasMax = meta.MaxValue.HasValue;
        if (hasMin && hasMax && (v < meta.MinValue!.Value || v > meta.MaxValue!.Value))
            return $"must be between {FormatNumber(meta.MinValue.Value)} and {FormatNumber(meta.MaxValue.Value)}";
        if (hasMin && !hasMax && v < meta.MinValue!.Value)
            return $"must be at least {FormatNumber(meta.MinValue.Value)}";
        if (!hasMin && hasMax && v > meta.MaxValue!.Value)
            return $"must be at most {FormatNumber(meta.MaxValue.Value)}";
        return null;
    }

    internal static string? OpacityError(IndicatorParameterMetadata meta, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "cannot be empty";
        if (!TryParseNumber(raw, out double v)) return "must be a number";
        if (v != Math.Truncate(v)) return "must be a whole number";
        if (v < 0 || v > 100) return "must be between 0 and 100";
        return null;
    }

    internal static string? RangeHint(IndicatorParameterMetadata meta)
    {
        if (!meta.MinValue.HasValue && !meta.MaxValue.HasValue) return null;
        string text;
        if (meta.MinValue.HasValue && meta.MaxValue.HasValue)
            text = $"From {FormatNumber(meta.MinValue.Value)} to {FormatNumber(meta.MaxValue.Value)}";
        else if (meta.MinValue.HasValue)
            text = $"From {FormatNumber(meta.MinValue.Value)}";
        else
            text = $"Up to {FormatNumber(meta.MaxValue!.Value)}";
        if (meta.Step.HasValue) text += $", step {FormatNumber(meta.Step.Value)}";
        return text;
    }

    internal static bool ValidSession(string? raw) =>
        raw != null && SessionPattern.IsMatch(raw.Trim());

    internal static string FormatTimeUtc(double epochMs)
    {
        try
        {
            var utc = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(epochMs, MidpointRounding.AwayFromZero)).UtcDateTime;
            return utc.ToString("yyyy-MM-dd HH:mm", Inv);
        }
        catch
        {
            return FormatNumber(epochMs);
        }
    }

    internal static bool TryParseTimeUtc(string? raw, out double epochMs)
    {
        epochMs = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string text = raw.Trim();
        if (!DateTime.TryParseExact(text, new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd" }, Inv,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
            return false;
        epochMs = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        return true;
    }

    internal static bool TryParseTimeframe(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string t = raw.Trim();
        var m = TimeframePattern.Match(t);
        if (!m.Success) return false;
        if (m.Groups[1].Success)
            return int.TryParse(m.Groups[1].Value, NumberStyles.Integer, Inv, out int n) && n > 0;
        if (m.Groups[4].Success)
            return int.TryParse(m.Groups[4].Value, NumberStyles.Integer, Inv, out int n) && n > 0;
        return true;
    }

    internal static string TimeframeName(string? raw)
    {
        string t = (raw ?? "").Trim();
        if (t.Length == 0) return "Same as chart";
        var m = TimeframePattern.Match(t);
        if (!m.Success) return $"Custom: {t}";
        int n = 1;
        string unit = "";
        if (m.Groups[1].Success) { n = int.Parse(m.Groups[1].Value, Inv); unit = m.Groups[2].Value; }
        else if (m.Groups[3].Success) { unit = m.Groups[3].Value; }
        else { n = int.Parse(m.Groups[4].Value, Inv); unit = ""; }
        if (n <= 0) return $"Custom: {t}";
        switch (unit)
        {
            case "S": return Count(n, "second");
            case "D": return Count(n, "day");
            case "W": return Count(n, "week");
            case "M": return Count(n, "month");
            default:
                if (n % 60 == 0) return Count(n / 60, "hour");
                return Count(n, "minute");
        }
    }

    private static string Count(int n, string word) => $"{n.ToString(Inv)} {word}{(n == 1 ? "" : "s")}";

    internal static string TimeframeOptionLabel(string raw) =>
        TryParseTimeframe(raw) ? TimeframeName(raw) : raw;

    internal static bool TryParsePineColour(string? text, out byte r, out byte g, out byte b, out byte a)
    {
        r = g = b = 0;
        a = 255;
        if (text == null) return false;
        string t = text.Trim();
        if (t.StartsWith('#')) t = t[1..];
        if (t.Length is not (6 or 8) || !t.All(Uri.IsHexDigit)) return false;
        uint v = uint.Parse(t, NumberStyles.HexNumber, Inv);
        if (t.Length == 6)
        {
            r = (byte)(v >> 16); g = (byte)(v >> 8); b = (byte)v; a = 255;
        }
        else
        {
            r = (byte)(v >> 24); g = (byte)(v >> 16); b = (byte)(v >> 8); a = (byte)v;
        }
        return true;
    }

    internal static string? NormalisePineColour(string? text) =>
        TryParsePineColour(text, out var r, out var g, out var b, out var a)
            ? $"#{r:X2}{g:X2}{b:X2}{a:X2}"
            : null;

    internal static bool IsOpaqueDefault(IndicatorParameterMetadata meta) =>
        TryParsePineColour(DefaultText(meta), out _, out _, out _, out var a) && a == 255;

    internal static bool HasOpacity(IndicatorParameterMetadata meta) =>
        meta.InputKind == "color" &&
        TryParsePineColour(DefaultText(meta), out _, out _, out _, out var a) && a != 255;

    /// <summary>ColourField reads and writes #RRGGBB or #AARRGGBB (SkiaSharp's order). Pine's text
    /// is #RRGGBBAA, so both directions convert here.</summary>
    internal static string ToColorField(string? pine)
    {
        if (!TryParsePineColour(pine, out var r, out var g, out var b, out var a))
            return NormalisePineColour(pine) ?? "";
        return a == 255 ? $"#{r:X2}{g:X2}{b:X2}" : $"#{a:X2}{r:X2}{g:X2}{b:X2}";
    }

    internal static string FromColorField(string? argb, byte alpha)
    {
        if (argb == null) return "";
        string t = argb.Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => $"{c}{c}"));
        if (t.Length == 6)
            return $"#{t.ToUpperInvariant()}{alpha:X2}";
        if (t.Length == 8)
            return $"#{t[2..].ToUpperInvariant()}{alpha:X2}";
        return argb;
    }

    internal static (byte R, byte G, byte B, byte A) SplitPineColour(string? pine)
    {
        if (!TryParsePineColour(pine, out var r, out var g, out var b, out var a))
            return (0, 0, 0, 255);
        return (r, g, b, a);
    }

    internal static int OpacityPercent(byte alpha) => (int)Math.Round(alpha * 100.0 / 255.0, MidpointRounding.AwayFromZero);

    internal static byte AlphaFromOpacity(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        return (byte)Math.Clamp((int)Math.Round(percent * 255.0 / 100.0, MidpointRounding.AwayFromZero), 0, 255);
    }

    internal static string ColourName(string? pine)
    {
        string argb = ToColorField(pine);
        int idx = ColorChoices.Find(argb);
        if (idx >= 0) return ColorChoices.Named[idx].Name;
        string described = ColorChoices.Describe(argb);
        if (described.Length > 0)
            return char.ToUpperInvariant(described[0]) + described[1..];
        return NormalisePineColour(pine) ?? (pine ?? "");
    }

    internal static string SourceLabel(string? value)
    {
        foreach (var (v, label) in SourceOptions)
            if (v == value) return label;
        return value ?? "";
    }

    internal static string DefaultTextForField(IndicatorParameterMetadata meta)
    {
        string kind = meta.InputKind ?? "";
        if (kind == "bool") return DefaultBool(meta) ? "on" : "off";
        if (kind is "int" or "float" or "price") return FormatNumber(DefaultNumber(meta));
        if (kind == "time") return FormatTimeUtc(DefaultNumber(meta));
        if (kind == "color") return ColourName(DefaultText(meta));
        if (kind == "source") return SourceLabel(DefaultText(meta));
        if (kind == "timeframe") return TimeframeName(DefaultText(meta));
        string text = DefaultText(meta);
        if (kind is "string" or "text_area" or "symbol" or "session" && text.Length == 0)
            return "empty";
        return text;
    }
}
