using System.Globalization;
using System.Runtime.CompilerServices;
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

    public static bool IsPineMarkerKind(ChartSeries series, ComponentConfig comp)
        => comp.PineKind is "shape" or "char" or "arrow"
           || (comp.PineKind == "plot" && !IsContinuous(series, comp)
               && comp.DisplayType is ComponentDisplayType.Dot or ComponentDisplayType.Cross);

    // ── Gates on the chart's own loaded data ─────────────────────────────────
    // The provider's metadata is shared by every chart running the script and was measured on
    // a synthetic probe, so the colour gate, continuous dots and the marker density gate are
    // measured here, on the bars this chart has loaded. Cached per data array and its length:
    // the arrays are replaced on a full recalculation, and a live tick changing one bar does
    // not move a gate measured over the whole history.

    private sealed record Measured<T>(int Length, T Value);
    private static readonly ConditionalWeakTable<double[], Measured<ColourGate>> GateCache = new();
    private static readonly ConditionalWeakTable<double[], Measured<int>> DensityCache = new();
    private static readonly ConditionalWeakTable<double[], Measured<int>> MarkerDensityCache = new();

    /// <summary>The noise gate measured on this chart's loaded bars; null before any data.</summary>
    public static ColourGate? LoadedColourGate(ChartSeries series, ComponentConfig comp)
    {
        var argb = series.GetComponentData(comp.Name + ComponentCompanions.Argb);
        if (argb.Length == 0) return null;
        if (GateCache.TryGetValue(argb, out var hit) && hit.Length == argb.Length) return hit.Value;
        var colours = new double?[argb.Length];
        for (int i = 0; i < argb.Length; i++) colours[i] = argb[i];
        // A colour-only output (tint, bar colour, fill) has no value of its own: every loaded bar
        // counts as a bar the colour was asked for.
        var gate = comp.PineKind is "bgcolor" or "barcolor" or "fill"
            ? ComputeColourGate(colours, comp.PineIsGradient)
            : ComputeColourGate(series.GetComponentData(comp.Name), colours, comp.PineIsGradient);
        GateCache.AddOrUpdate(argb, new Measured<ColourGate>(argb.Length, gate));
        return gate;
    }

    /// <summary>Whether bar close says this component's colour changes: the user's choice, else
    /// the noise gate on the loaded bars, else the provider's default before any data.</summary>
    public static bool SaysColourChanges(ChartSeries series, ComponentConfig comp)
        => comp.UserSayColourChanges ?? LoadedColourGate(series, comp)?.On ?? comp.SayColourChanges;

    /// <summary>A smooth sweep: the script asked for a gradient, or the loaded bars show more than
    /// <see cref="GradientNameThreshold"/> colour names.</summary>
    public static bool IsSmooth(ChartSeries series, ComponentConfig comp)
        => comp.PineIsGradient || LoadedColourGate(series, comp)?.Gradient == true;

    /// <summary>The distinct colour names over the loaded bars (cached with the gate).</summary>
    public static int ColourNameCount(ChartSeries series, ComponentConfig comp)
        => LoadedColourGate(series, comp)?.Names ?? 0;

    /// <summary>A Pine circles or cross plot with a value on more than
    /// <see cref="MarkerDensityPct"/> of loaded bars is a dotted line (Parabolic SAR), not a signal.</summary>
    public static bool IsContinuous(ChartSeries series, ComponentConfig comp)
    {
        if (comp.PineKind != "plot" || comp.DisplayType is not (ComponentDisplayType.Dot or ComponentDisplayType.Cross))
            return false;
        var values = series.GetComponentData(comp.Name);
        if (values.Length == 0) return comp.PineIsContinuous;
        if (!DensityCache.TryGetValue(values, out var hit) || hit.Length != values.Length)
        {
            hit = new Measured<int>(values.Length, MarkerDensityPercent(values));
            DensityCache.AddOrUpdate(values, hit);
        }
        return hit.Value > MarkerDensityPct;
    }

    /// <summary>The percentage of loaded bars a Pine marker fires on. A shape or character at a
    /// bar location, and an arrow, fire where the series is non-zero; one at an absolute value
    /// fires wherever it has a value.</summary>
    public static int LoadedMarkerDensity(ChartSeries series, ComponentConfig comp)
    {
        var values = series.GetComponentData(comp.Name);
        if (values.Length == 0) return 0;
        if (MarkerDensityCache.TryGetValue(values, out var hit) && hit.Length == values.Length) return hit.Value;
        bool zeroMeansNoDraw = comp.PineKind == "arrow"
            || (comp.PineKind is "shape" or "char" && comp.MarkerAnchor != MarkerAnchor.Value);
        int pct = MarkerDensityPercent(values, zeroMeansNoDraw: zeroMeansNoDraw);
        MarkerDensityCache.AddOrUpdate(values, new Measured<int>(values.Length, pct));
        return pct;
    }

    /// <summary>A Pine marker firing on more than <see cref="MarkerDensityPct"/> of loaded bars is
    /// not narrated at bar close unless the user picked it with N. It is still drawn, heard
    /// when arrowing and listed; only the unprompted bar-close clause is held back.</summary>
    public static bool IsQuietByDensity(ChartSeries series, ComponentConfig comp)
        => comp.PineKind is "shape" or "char" or "arrow"
           && !comp.IsAutoNarrated
           && LoadedMarkerDensity(series, comp) > MarkerDensityPct;

    /// <summary>The Properties note for a Pine component, measured on the loaded bars.</summary>
    public static string? LoadedSpeechNote(ChartSeries series, ComponentConfig comp)
    {
        if (comp.PineKind is "shape" or "char" or "arrow")
        {
            int pct = LoadedMarkerDensity(series, comp);
            return pct > MarkerDensityPct
                ? $"Fires on {pct}% of bars, so it is not narrated at bar close until you pick it with N."
                : null;
        }
        return LoadedColourGate(series, comp)?.Description ?? comp.SpeechNote;
    }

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
            : $"Colour takes {names.Count} {(names.Count == 1 ? "name" : "names")} and changes on {pct}% of bars, so changes are {(on ? "spoken" : "not spoken")} by default.";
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

    public static bool HasEmojiOrSymbol(string text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (PineEmojiNames.LooksLikeEmojiOrSymbol(rune.Value)) return true;
        return false;
    }

    /// <summary>True when marker text is worth saying: any letter or digit ("TP", "B", "1"), or an
    /// emoji/symbol whose name is said. Punctuation alone ("-", ".") falls back to the shape.
    /// Cody, 2026-12-22: any text, since "TP" tells more than "Up triangle below bar".</summary>
    public static bool IsSpokenMarkerText(string? text)
    {
        string tidy = TidyText(text);
        return tidy.Length > 0 && (tidy.Any(char.IsLetterOrDigit) || HasEmojiOrSymbol(tidy));
    }

    /// <summary>Emoji and symbols replaced by their CLDR names, or dropped when the setting is off.
    /// Whitespace is collapsed and trimmed afterwards.</summary>
    public static string TextForSpeech(string? text, bool sayEmojiNames)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder(text.Length + 8);
        var runes = text.EnumerateRunes().ToList();
        for (int i = 0; i < runes.Count; i++)
        {
            var rune = runes[i];
            // Two regional indicator letters are a flag: "flag US", never "emoji emoji".
            if (PineEmojiNames.RegionalLetter(rune.Value) is char first
                && i + 1 < runes.Count && PineEmojiNames.RegionalLetter(runes[i + 1].Value) is char second)
            {
                if (sayEmojiNames) sb.Append(" flag ").Append(first).Append(second).Append(' ');
                i++;
                continue;
            }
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

    /// <summary>True when <paramref name="part"/> appears in <paramref name="whole"/> as whole words, so
    /// "Long" is in "Long entry" but "L" is not in "Title".</summary>
    private static bool ContainsWords(string whole, string part) =>
        $" {whole} ".Contains($" {part} ", StringComparison.OrdinalIgnoreCase);

    /// <summary>"Title: text" when both exist and the text adds words, else the one name.</summary>
    public static string MarkerSpokenName(ComponentConfig comp, bool sayEmojiNames)
    {
        string title = TextForSpeech(comp.PineTitle, sayEmojiNames);
        string text = IsSpokenMarkerText(comp.PineText) ? TextForSpeech(comp.PineText, sayEmojiNames) : "";
        if (title.Length > 0)
        {
            if (text.Length > 0 && !ContainsWords(title, text) && !ContainsWords(text, title))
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

    /// <summary>"from line 4" for an untitled output, taken from its script line label
    /// ("Line 4: plot(close)"); empty when it has a title or no line. The code itself is in
    /// Properties, not read in the detail key.</summary>
    public static string FromLine(ComponentConfig comp)
    {
        if (!string.IsNullOrEmpty(comp.PineTitle) || string.IsNullOrEmpty(comp.ScriptLine)) return "";
        var m = System.Text.RegularExpressions.Regex.Match(comp.ScriptLine, @"^Line (\d+):");
        return m.Success ? "from line " + m.Groups[1].Value : "";
    }

    /// <summary>One Pine plot's reading at a bar for the detail key: its value in the script's own
    /// format, "not drawn" or "no value", its colour when the plot uses more than one, and
    /// "from line N" when untitled.</summary>
    public static string DetailReading(ChartSeries series, ComponentConfig comp, int index, bool labelled)
    {
        string label = comp.DisplayName ?? comp.Name;
        var data = series.GetComponentData(comp.Name);
        double v = index >= 0 && index < data.Length ? data[index] : double.NaN;
        string text = FormatValue(v, comp.PineFormat, comp.PinePrecision);
        var argb = series.GetComponentData(comp.Name + ComponentCompanions.Argb);
        double? packed = index >= 0 && index < argb.Length ? argb[index] : null;
        bool drawn = argb.Length == 0 || IsDrawn(packed);
        string reading;
        if (double.IsNaN(v)) reading = $"{label}: no value";
        else if (!drawn) reading = $"{label} not drawn; value {text}";
        else
        {
            reading = labelled ? $"{label} {text}" : text;
            if (argb.Length > 0 && ColourNameCount(series, comp) > 1 && PineColourName(packed) is string colour)
                reading += " in " + colour;
        }
        string from = FromLine(comp);
        return from.Length > 0 ? reading + ", " + from : reading;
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
