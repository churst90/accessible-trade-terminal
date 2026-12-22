using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// Speech rules that apply to a component of a Pine script only. Built-ins never go through
/// here, so no built-in narration, look or colour name changes because a Pine rule was added.
/// </summary>
public static class PineSpeech
{
    /// <summary>A colour is spoken by default only up to this many distinct names.</summary>
    public const int GateMaxNames = 3;
    /// <summary>And only when its name changes on at most this percentage of drawn bars.</summary>
    public const int GateMaxChangePct = 20;
    /// <summary>A marker firing on more than this percentage of loaded bars defaults Narrate OFF.</summary>
    public const int MarkerDensityPct = 25;
    /// <summary>More colour names than this is treated as a smooth sweep.</summary>
    public const int GradientNameThreshold = 12;

    public static bool IsPineCode(string? code)
        => !string.IsNullOrEmpty(code)
           && code.StartsWith(PineIndicatorProvider.CodePrefix, StringComparison.OrdinalIgnoreCase);

    public static bool IsPine(ChartSeries? series) => series != null && IsPineCode(series.IndicatorCode);

    public static bool IsPine(ComponentConfig? comp) => comp?.PineKind != null;

    public static bool IsPineMarkerKind(ComponentConfig comp)
        => comp.PineKind is "shape" or "char" or "arrow"
           || (comp.PineKind == "plot" && !comp.PineIsContinuous
               && comp.DisplayType is ComponentDisplayType.Dot or ComponentDisplayType.Cross);

    /// <summary>The opaque name of a Pine colour: an exact Pine constant word, else the app's hue
    /// name on the opaque colour. Never "faint" for Pine.</summary>
    public static string PineColourName(uint argb) => MarkerLook.PineColorName(argb);

    public static string? PineColourName(double? packed)
    {
        if (packed is not double d || double.IsNaN(d) || double.IsInfinity(d)) return null;
        uint argb = (uint)d;
        return (argb >> 24) == 0 ? null : PineColourName(argb);
    }

    public static bool IsDrawn(double? packed)
    {
        if (packed is not double d || double.IsNaN(d) || double.IsInfinity(d)) return false;
        return (((uint)d) >> 24) != 0;
    }

    public sealed record ColourGate(bool On, int Names, int ChangePct, string Description, bool Gradient);

    /// <summary>
    /// The noise gate over a plot's loaded history: on when the colour takes at most
    /// <see cref="GateMaxNames"/> distinct names and changes on at most <see cref="GateMaxChangePct"/>
    /// percent of its drawn bars. Na gaps are skipped and do not count as changes.
    /// </summary>
    public static ColourGate ComputeColourGate(IReadOnlyList<double> values, IReadOnlyList<double?> colours,
        bool gradient = false)
    {
        var names = new List<string>();
        int drawn = 0, changes = 0;
        string? previous = null;
        int n = Math.Min(values.Count, colours.Count);
        for (int i = 0; i < n; i++)
        {
            if (double.IsNaN(values[i])) continue;
            if (!IsDrawn(colours[i])) continue;
            string name = PineColourName(colours[i])!;
            if (!names.Contains(name, StringComparer.Ordinal)) names.Add(name);
            if (previous != null && previous != name) changes++;
            previous = name;
            drawn++;
        }
        int pct = drawn > 0 ? (int)Math.Round(changes * 100.0 / drawn, MidpointRounding.AwayFromZero) : 0;
        bool smooth = gradient || names.Count > GradientNameThreshold;
        bool on = !smooth && names.Count <= GateMaxNames && pct <= GateMaxChangePct;
        string description = smooth
            ? "Colour varies smoothly."
            : $"Colour takes {names.Count} {(names.Count == 1 ? "name" : "names")} and changes on {pct}% of bars; {(on ? "spoken" : "not spoken")}.";
        return new ColourGate(on, names.Count, pct, description, smooth);
    }

    /// <summary>Colour gate for a colour-only component (bgcolor, barcolor, fill): every loaded bar
    /// counts as a bar the colour was asked for.</summary>
    public static ColourGate ComputeColourGate(IReadOnlyList<double?> colours, bool gradient = false)
    {
        var values = new double[colours.Count];
        for (int i = 0; i < values.Length; i++) values[i] = 0;
        return ComputeColourGate(values, colours, gradient);
    }

    public static int MarkerDensityPercent(IReadOnlyList<double> values, IReadOnlyList<double>? open = null,
        bool zeroMeansNoDraw = false)
    {
        int total = values.Count, fired = 0;
        for (int i = 0; i < total; i++)
            if (!double.IsNaN(values[i]) && (open == null || !double.IsNaN(open[i]))
                && (!zeroMeansNoDraw || values[i] != 0)) fired++;
        return total > 0 ? (int)Math.Round(fired * 100.0 / total, MidpointRounding.AwayFromZero) : 0;
    }

    public static string TidyText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string joined = string.Join(' ', parts);
        return joined.Length <= 60 ? joined : joined[..60].TrimEnd();
    }

    public static int LetterCount(string text)
    {
        int n = 0;
        foreach (char c in text) if (char.IsLetter(c)) n++;
        return n;
    }

    public static bool HasEmojiOrSymbol(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (PineEmojiNames.LooksLikeEmojiOrSymbol(rune.Value)) return true;
        return false;
    }

    /// <summary>True when marker text is words worth saying: three or more letters, or an emoji/symbol
    /// whose name is said. "L", "S" and "xx" are glyphs, not names.</summary>
    public static bool IsSpokenMarkerText(string? text)
    {
        string tidy = TidyText(text);
        return tidy.Length > 0 && (LetterCount(tidy) >= 3 || HasEmojiOrSymbol(tidy));
    }

    /// <summary>Emoji and symbols replaced by their CLDR names, or dropped when the setting is off.
    /// Whitespace is collapsed and trimmed afterwards.</summary>
    public static string TextForSpeech(string? text, bool sayEmojiNames)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder(text.Length + 8);
        foreach (var rune in text.EnumerateRunes())
        {
            if (!PineEmojiNames.LooksLikeEmojiOrSymbol(rune.Value))
            {
                sb.Append(rune.ToString());
                continue;
            }
            string key = rune.ToString();
            if (PineEmojiNames.TryName(key, out var known))
            {
                if (sayEmojiNames) { sb.Append(' ').Append(known).Append(' '); }
                continue;
            }
            string? fallback = PineEmojiNames.NameOf(rune.Value);
            if (fallback == null) continue;
            if (sayEmojiNames) sb.Append(' ').Append(fallback).Append(' ');
        }
        return TidyText(sb.ToString());
    }

    /// <summary>The spoken name of a marker: its title, else its text, else its shape and location.
    /// When the emoji setting is off and nothing is left, falls back to the shape name.</summary>
    public static string MarkerName(ComponentConfig comp, bool sayEmojiNames)
    {
        string title = TextForSpeech(comp.PineTitle, sayEmojiNames);
        if (title.Length > 0) return title;
        string text = IsSpokenMarkerText(comp.PineText) ? TextForSpeech(comp.PineText, sayEmojiNames) : "";
        if (text.Length > 0) return text;
        return comp.PineFallbackName ?? comp.DisplayName;
    }

    /// <summary>"Title: text" when both exist and the text adds words, else the one name.</summary>
    public static string MarkerSpokenName(ComponentConfig comp, bool sayEmojiNames)
    {
        string title = TextForSpeech(comp.PineTitle, sayEmojiNames);
        string text = IsSpokenMarkerText(comp.PineText) ? TextForSpeech(comp.PineText, sayEmojiNames) : "";
        if (title.Length > 0)
        {
            if (text.Length > 0
                && !title.Contains(text, StringComparison.OrdinalIgnoreCase)
                && !text.Contains(title, StringComparison.OrdinalIgnoreCase))
                return $"{title}: {text}";
            return title;
        }
        if (text.Length > 0) return text;
        return comp.PineFallbackName ?? comp.DisplayName;
    }

    public static string ShapeWord(string? shape) => shape switch
    {
        "triangleup" => "up triangle",
        "triangledown" => "down triangle",
        "diamond" => "diamond",
        "square" => "square",
        "xcross" or "cross" => "X",
        "circle" => "circle",
        "arrowup" => "up arrow",
        "arrowdown" => "down arrow",
        "flag" => "flag",
        "labelup" => "up label",
        "labeldown" => "down label",
        _ => "marker",
    };

    public static string LocationWord(string? location) => location switch
    {
        "abovebar" => "above bar",
        "belowbar" => "below bar",
        "top" => "top of pane",
        "bottom" => "bottom of pane",
        "absolute" => "at value",
        _ => "above bar",
    };

    public static string FallbackMarkerName(string? shape, string? location, string? charGlyph = null)
    {
        string shapePart = shape != null ? ShapeWord(shape)
            : charGlyph != null && PineEmojiNames.TryName(charGlyph, out var named) ? named
            : "marker";
        string locationPart = LocationWord(location);
        string name = $"{shapePart} {locationPart}";
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    public static string MarkerMessage(ComponentConfig comp, string price, double value, bool sayEmojiNames)
    {
        string name = MarkerSpokenName(comp, sayEmojiNames);
        if (string.IsNullOrWhiteSpace(name)) name = comp.PineFallbackName ?? comp.DisplayName;
        if (comp.PineKind == "arrow")
        {
            string dir = value > 0 ? "up arrow" : "down arrow";
            string title = TextForSpeech(comp.PineTitle, sayEmojiNames);
            if (title.Length == 0)
            {
                string text = IsSpokenMarkerText(comp.PineText) ? TextForSpeech(comp.PineText, sayEmojiNames) : "";
                title = text.Length > 0 ? text : comp.PineFallbackName ?? "arrow";
            }
            return $"{title}: {dir} at {price}.";
        }
        return $"{name} at {price}.";
    }

    public static string FormatValue(double value, string? format, int? precision)
    {
        if (double.IsNaN(value)) return "no value";
        if (string.Equals(format, "percent", StringComparison.OrdinalIgnoreCase))
        {
            int p = precision ?? 1;
            return value.ToString("F" + p.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) + " percent";
        }
        if (string.Equals(format, "volume", StringComparison.OrdinalIgnoreCase))
            return QuantityFormatter.FormatSpoken(value);
        if (precision is int dp)
            return value.ToString("F" + dp.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return SpeechPriceFormatter.FormatPrice(value);
    }
}
