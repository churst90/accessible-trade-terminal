using AccessibleTrader.Core.Services.Accessibility;
using SkiaSharp;

namespace AccessibleTrader.BlazorClient.Components;

/// <summary>
/// The named colours <see cref="ColorField"/> offers, and the reading of a typed hex value.
///
/// <para>
/// Each name is the word the chart's own speech uses for that colour
/// (<see cref="MarkerLook.ColorName"/>), so a line set to "Orange" here is "orange" when a signal
/// on it is described; a test holds every entry to that. Alphabetical, so a letter typed on the
/// list jumps to the colour.
/// </para>
/// </summary>
internal static class ColorChoices
{
    internal static readonly IReadOnlyList<(string Name, string Hex)> Named = new (string, string)[]
    {
        ("Black", "#000000"), ("Blue", "#2962FF"), ("Brown", "#8B4513"), ("Cyan", "#00BCD4"),
        ("Dark blue", "#1A237E"), ("Dark gray", "#424242"), ("Dark green", "#1B5E20"), ("Dark red", "#8B0000"),
        ("Gray", "#808080"), ("Green", "#00C853"), ("Light blue", "#90CAF9"), ("Light gray", "#BDBDBD"),
        ("Light green", "#C8E6C9"), ("Light red", "#EF9A9A"), ("Magenta", "#F000D0"), ("Orange", "#FF9800"),
        ("Pink", "#E91E63"), ("Purple", "#9C27B0"), ("Red", "#F23645"), ("Teal", "#26A69A"),
        ("White", "#FFFFFF"), ("Yellow", "#FFEB3B"),
    };

    /// <summary>
    /// "#ff9800", "FF9800" and "#f90" are all "#FF9800"; eight digits are kept as SkiaSharp reads
    /// them, alpha first (#AARRGGBB). Null when the text is not a colour.
    /// </summary>
    internal static string? Normalise(string? raw)
    {
        string t = (raw ?? "").Trim().TrimStart('#');
        if (t.Length is not (3 or 6 or 8) || !t.All(Uri.IsHexDigit)) return null;
        if (t.Length == 3) t = string.Concat(t.Select(c => $"{c}{c}"));
        return "#" + t.ToUpperInvariant();
    }

    /// <summary>The entry of <see cref="Named"/> that is <paramref name="hex"/>, or -1. A fully
    /// opaque eight-digit value matches its six-digit colour.</summary>
    internal static int Find(string? hex)
    {
        string? n = Normalise(hex);
        if (n is { Length: 9 } && n.StartsWith("#FF", StringComparison.Ordinal)) n = "#" + n[3..];
        for (int i = 0; i < Named.Count; i++)
            if (Named[i].Hex == n) return i;
        return -1;
    }

    /// <summary>The spoken word for any colour, "faint red" and all; empty when it is not one.</summary>
    internal static string Describe(string? hex)
        => Normalise(hex) is { } n && SKColor.TryParse(n, out var c) ? MarkerLook.ColorName(c) : "";

    /// <summary>The same colour as CSS writes it: CSS puts the alpha LAST (#RRGGBBAA).</summary>
    internal static string Css(string? hex)
        => Normalise(hex) is { } n ? (n.Length == 9 ? "#" + n[3..] + n[1..3] : n) : "transparent";
}
