using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;
using SkiaSharp;

namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// What a signal marker looks like on the chart, in words: "Large green dot." And what colour a
    /// line is: "Orange line."
    ///
    /// <para>
    /// Cody, 2026-10-22, asked for the descriptors so the signals can be talked about with people who
    /// trade by looking: they say "the big green dot" and "the red triangle above the candle", and a
    /// signal heard only by its name ("Buy") cannot be matched to that. Opt-in under Settings, Speech,
    /// "Say what signals look like" (<see cref="WorkspaceState.DescribeSignalLooks"/>), because it
    /// lengthens every signal it is added to.
    /// </para>
    ///
    /// <para>
    /// Four parts, each read from what the chart draws rather than from what the provider declared:
    /// the shape (<see cref="ComponentConfig.DisplayType"/>; an Arrow's direction is its sign), the
    /// size (<see cref="ComponentConfig.Thickness"/>, which sizes every marker), the colour PAINTED
    /// at that bar (<see cref="StandardRenderers.MarkerColorAt"/>, the renderers' own choice, so a
    /// colour rule or a user's recolour is what is said), and where it sits when it is pinned to the
    /// candle rather than to a value (<see cref="ComponentConfig.MarkerAnchor"/>).
    /// </para>
    ///
    /// <para>
    /// Cody, 2026-10-23: the "Drawn as" in front is gone (it said nothing the description did not),
    /// and every line says its colour too, "so when someone says orange or blue line they can tell
    /// by ear" (<see cref="LineSentence"/>).
    /// </para>
    /// </summary>
    public static class MarkerLook
    {
        /// <summary>Below this a marker is drawn noticeably smaller than the shipped signals
        /// (the default line thickness, 2, is "small").</summary>
        internal const float SmallBelow = 2.5f;
        /// <summary>From here a marker is drawn noticeably larger: Cipher B's big green and red dots
        /// (5) are "large", its ordinary dots (3 and 3.5) carry no size word.</summary>
        internal const float LargeFrom = 4.5f;

        /// <summary>"Large green dot." when the setting is on and a marker is drawn on this bar;
        /// empty otherwise.</summary>
        public static string Sentence(WorkspaceState state, ChartSeries series, ComponentConfig comp, int dataIndex)
            => state.DescribeSignalLooks ? Sentence(series, comp, dataIndex) : "";

        /// <summary>"Large green dot." for a marker drawn on this bar; empty when the component is
        /// not a marker, is hidden, or has nothing on this bar.</summary>
        public static string Sentence(ChartSeries series, ComponentConfig comp, int dataIndex)
        {
            string look = Describe(series, comp, dataIndex);
            return look.Length == 0 ? "" : Capitalise(look) + ".";
        }

        /// <summary>
        /// The display types drawn as a line or an area, which say their colour.
        /// </summary>
        private static readonly HashSet<ComponentDisplayType> LineTypes = new()
        {
            ComponentDisplayType.Line, ComponentDisplayType.StepLine, ComponentDisplayType.Oscillator,
            ComponentDisplayType.Area, ComponentDisplayType.ZeroArea,
        };

        /// <summary>
        /// The display types drawn as bars, which say their colour as "{colour} bar": volume wears
        /// the Bar type, and MACD, Cipher B and the other zero-cross histograms wear Histogram.
        /// </summary>
        private static readonly HashSet<ComponentDisplayType> BarTypes = new()
        {
            ComponentDisplayType.Bar, ComponentDisplayType.Histogram,
        };

        /// <summary>
        /// "Orange line." or "Green bar." for a visible line, area or bar with a value on this bar.
        /// Said on arriving at the component (<paramref name="fromIndex"/> below zero: the user just
        /// moved onto it), and otherwise only when the colour's NAME differs from the one at
        /// <paramref name="fromIndex"/>, the bar the user was on before this move. So a sweep along
        /// an orange line is silent about it, and a line that turns from green to red says so on the
        /// first bar heard in the new colour, in either direction and after a jump. Empty otherwise.
        ///
        /// <para>
        /// Cody, 2026-11-17: "sometimes I may hear 'faint green line' when I'm far away from a
        /// transition." It compared with the bar to the LEFT, not the bar the user came from, so
        /// arrowing leftward said the old colour one bar before the change and nothing on the
        /// change itself, and a jump said it wherever the landing bar's left neighbour differed.
        /// </para>
        ///
        /// <para>The bar arguments are optional so the line callers keep their old shape; a bar
        /// needs them to know the candle direction and the theme it was painted in.</para>
        /// </summary>
        public static string LineSentence(ChartSeries series, ComponentConfig comp, int dataIndex, int fromIndex,
            ChartTheme? theme = null, Ohlcv? bar = null, Ohlcv? fromBar = null)
            => ChangeSentence(DescribeLineOrBar(series, comp, dataIndex, theme, bar),
                fromIndex >= 0 ? DescribeLineOrBar(series, comp, fromIndex, theme, fromBar) : null);

        /// <summary>
        /// "Green bar." for a visible bar-like component with a value on this bar, as
        /// <see cref="LineSentence"/> says a line's colour: on arrival, otherwise only when the
        /// name differs from the bar the user came from, either way and after a jump. The colour
        /// is <see cref="StandardRenderers.BarColorAt"/>, the paint the renderer uses — colour
        /// rules, candle direction and recolourings included.
        /// </summary>
        public static string BarSentence(ChartTheme? theme, ChartSeries series, ComponentConfig comp,
            int dataIndex, int fromIndex, Ohlcv? bar, Ohlcv? fromBar)
            => LineSentence(series, comp, dataIndex, fromIndex, theme, bar, fromBar);

        private static string DescribeLineOrBar(ChartSeries series, ComponentConfig comp, int dataIndex,
            ChartTheme? theme, Ohlcv? bar)
            => DescribeLine(series, comp, dataIndex, theme, bar);

        /// <summary>"green bar", "faint red bar" when a bar is drawn in that colour on this bar,
        /// or empty.</summary>
        public static string DescribeBar(ChartTheme? theme, ChartSeries series, ComponentConfig comp,
            int dataIndex, Ohlcv? bar)
        {
            if (!comp.IsVisible || !BarTypes.Contains(comp.DisplayType)) return "";
            var data = series.GetComponentData(comp.Name);
            if (data == null || dataIndex < 0 || dataIndex >= data.Length || double.IsNaN(data[dataIndex])) return "";
            string colour = ColourWord(comp, StandardRenderers.BarColorAt(theme, comp, data, dataIndex, bar));
            return $"{colour} bar";
        }

        /// <summary>The one comparison for "say it on arrival, then only on change": the look is
        /// said when it is not empty and differs from the one at the bar the user came from
        /// (<paramref name="previous"/> null means there is no such bar).</summary>
        private static string ChangeSentence(string look, string? previous)
            => look.Length == 0 || previous == look ? "" : Capitalise(look) + ".";

        /// <summary>"orange line", "orange area" when a fill is drawn under it
        /// (<see cref="StandardRenderers.DrawsFill"/>), "green bar" for a bar-like type, or empty.
        /// Cody, 2026-11-17: one word for what is drawn; Cipher B's waves, money flow and wave gap
        /// are filled, so they are areas.</summary>
        public static string DescribeLine(ChartSeries series, ComponentConfig comp, int dataIndex,
            ChartTheme? theme = null, Ohlcv? bar = null)
        {
            if (!comp.IsVisible) return "";
            if (BarTypes.Contains(comp.DisplayType))
                return DescribeBar(theme, series, comp, dataIndex, bar);
            if (!LineTypes.Contains(comp.DisplayType)) return "";
            var data = series.GetComponentData(comp.Name);
            if (data == null || dataIndex < 0 || dataIndex >= data.Length || double.IsNaN(data[dataIndex])) return "";
            string colour = ColourWord(comp, StandardRenderers.LineColorAt(series, comp, dataIndex));
            return StandardRenderers.DrawsFill(comp) ? $"{colour} area" : $"{colour} line";
        }

        /// <summary>"large green dot below the candle", "large green dot below -60" (<see cref="LevelPlace"/>),
        /// or empty.</summary>
        public static string Describe(ChartSeries series, ComponentConfig comp, int dataIndex)
        {
            if (!comp.IsVisible || !AudioConstants.MarkerDisplayTypes.Contains(comp.DisplayType)) return "";
            var data = series.GetComponentData(comp.Name);
            if (data == null || dataIndex < 0 || dataIndex >= data.Length || double.IsNaN(data[dataIndex])) return "";

            string shape = Shape(comp, data[dataIndex]);
            string size = comp.Thickness < SmallBelow ? "small " : comp.Thickness >= LargeFrom ? "large " : "";
            string colour = ColourWord(comp, StandardRenderers.MarkerColorAt(series, comp, dataIndex));
            string where = comp.MarkerAnchor switch
            {
                MarkerAnchor.BelowBar => " below the candle",
                MarkerAnchor.AboveBar => " above the candle",
                MarkerAnchor.TopOfPane => " at the top of the pane",
                MarkerAnchor.BottomOfPane => " at the bottom of the pane",
                _ => LevelPlace(series, comp, data[dataIndex]),
            };
            return $"{size}{colour} {shape}{where}";
        }

        /// <summary>
        /// Where a mark drawn at its value sits against its indicator's own drawn level lines:
        /// " below -60", " above 0", " on 53"; empty when the indicator draws no levels.
        ///
        /// <para>
        /// Cody, 2026-11-17: say where every signal sits, for any indicator, "use a fixed value on
        /// the axis to use as a reference", not another part; "use the number of the level". The
        /// level named is the one the mark has passed going out from the middle line (the level
        /// whose role is <see cref="LevelRole.Neutral"/>, shown or hidden): the nearest level between
        /// the middle and the mark, so a Cipher B dot at -70 is "below -60", at -55 "below -53", at
        /// -40 "below 0". With no middle line declared, the nearest level. Apart from the middle,
        /// only levels shown and drawn on the chart count (Cipher B's undrawn 80/20 stochastic lines
        /// do not).
        /// A ZeroDot is drawn on the zero line whatever its value, so it gets no place.
        /// </para>
        /// </summary>
        internal static string LevelPlace(ChartSeries series, ComponentConfig comp, double value)
        {
            if (comp.DisplayType == ComponentDisplayType.ZeroDot || !double.IsFinite(value)) return "";
            // The middle line (Zero) is the reference whether it is shown or hidden: Cody, 2026-11-17,
            // "the 0 line should be used as the 'above' or 'below' phrasing ... it shouldn't hinge on
            // whether the 0 line is shown visually or not". His Cipher B charts hide Zero; read only
            // when shown, a dot at +96 was placed by the nearest line, "below 100".
            var mid = series.Levels.FirstOrDefault(l => l.EffectiveRole == LevelRole.Neutral && double.IsFinite(l.Value));
            var levels = series.Levels.Where(l => (l == mid || l.IsVisible && l.IsDrawn) && double.IsFinite(l.Value)).ToList();
            if (levels.Count == 0) return "";
            var on = levels.FirstOrDefault(l => Math.Abs(l.Value - value) <= 1e-9 * Math.Max(1, Math.Abs(l.Value)));
            if (on != null) return " on " + Number(on.Value);
            // Out from the middle: the furthest line the mark is past on its side (the middle itself
            // when it has passed no other). With no middle line declared, the nearest line.
            LevelConfig? past = mid == null
                ? levels.MinBy(l => Math.Abs(l.Value - value))
                : levels.Where(l => value > mid.Value ? l.Value >= mid.Value && l.Value < value : l.Value <= mid.Value && l.Value > value)
                        .MaxBy(l => Math.Abs(l.Value - mid.Value));
            if (past == null) return "";
            return (value > past.Value ? " above " : " below ") + Number(past.Value);
        }

        private static string Number(double v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        private static string Shape(ComponentConfig comp, double value) => comp.DisplayType switch
        {
            ComponentDisplayType.Dot or ComponentDisplayType.ZeroDot => "dot",
            // RenderArrow points up at or above zero, down below it.
            ComponentDisplayType.Arrow => value >= 0 ? "up arrow" : "down arrow",
            ComponentDisplayType.TriangleUp => "up triangle",
            ComponentDisplayType.TriangleDown => "down triangle",
            ComponentDisplayType.TriangleUpRing => string.IsNullOrWhiteSpace(comp.MarkerText)
                ? "up triangle with a ring"
                : $"up triangle with a ring marked {comp.MarkerText.Trim()}",
            ComponentDisplayType.Diamond => "diamond",
            ComponentDisplayType.Square => "square",
            // RenderCross draws the two diagonals: an X, not a plus.
            ComponentDisplayType.Cross => "X",
            ComponentDisplayType.CheckBox => "square with a check mark",
            ComponentDisplayType.RefreshBox => "square with circling arrows",
            _ => "marker",
        };

        /// <summary>
        /// The everyday name of a colour: one of white, gray, black, brown, red, orange, yellow, green,
        /// teal, cyan, blue, purple, pink or magenta, with "dark" or "light" in front at the ends of
        /// the lightness range. Tuned on every colour the built-in signal markers use. By hue and lightness rather than nearest-RGB, because a hue boundary is
        /// where people actually change the word: #3FFF00 and #00E676 are both "green" to the eye
        /// although they are far apart in RGB.
        ///
        /// <para>
        /// "faint" in front when the colour is drawn less than <see cref="FaintBelowAlpha"/> opaque.
        /// Cody, 2026-11-15: Cipher A's Red Diamond and Blood Diamond were both "red diamond". They
        /// ARE the same red, #F23645, as Market Cipher A draws them, but the Red Diamond at 55%
        /// opacity, so on the dark chart it is a dimmer, darker red, and smaller; the Blood Diamond
        /// is solid. The hue and lightness above are of the colour itself, not of what shows
        /// through it, so the word for that is "faint", not a darker shade that would change with
        /// the theme behind it.
        /// </para>
        /// </summary>
        public static string ColorName(SKColor c)
        {
            string name = HueName(c);
            return c.Alpha < FaintBelowAlpha ? "faint " + name : name;
        }

        /// <summary>
        /// A Pine colour: alpha forced opaque (Pine's normal way to write a soft fill), an exact
        /// match to one of Pine's 17 colour constants spoken by that constant's word, else the
        /// hue name of the opaque colour. Never "faint". The same name is used by bar close,
        /// arrowing and the detail key.
        /// </summary>
        public static string PineColorName(uint argb)
        {
            uint opaque = argb | 0xFF000000u;
            if (PineBuiltinRegistry.TryColourConstantName(opaque) is { } constant) return constant;
            return ColorName(new SKColor((byte)(opaque >> 16), (byte)(opaque >> 8), (byte)opaque));
        }

        private static string ColourWord(ComponentConfig comp, SKColor c)
            => PineSpeech.IsPine(comp) ? PineColorName((uint)c) : ColorName(c);

        /// <summary>Below this alpha (60%) a colour is said as "faint": Cipher A's Yellow Diamond (30%)
        /// and Red Diamond (55%). Not Cipher B's cross dots (80% and 65%), drawn as plain dots.</summary>
        internal const byte FaintBelowAlpha = 153;

        /// <summary>The hue word without "dark" or "light", and with teal counted as green: two
        /// colours in one family read as the same candle colour. Teal folds into green because the
        /// default theme's rising candle is teal (#26A69A), so a script painting its rising bars
        /// color.green is saying what the candle already says.</summary>
        public static string HueFamily(SKColor c)
        {
            string name = HueName(c.WithAlpha(255));
            if (name.StartsWith("dark ", StringComparison.Ordinal)) name = name[5..];
            else if (name.StartsWith("light ", StringComparison.Ordinal)) name = name[6..];
            return name == "teal" ? "green" : name;
        }

        private static string HueName(SKColor c)
        {
            c.ToHsl(out float h, out float s, out float l);   // h 0–360, s and l 0–100
            if (l >= 94) return "white";
            if (l <= 8) return "black";
            // Below 25% saturation a colour reads as a gray: Cipher C's pending box (#78909C, a
            // "blue gray" at 15%) is gray to the eye, not cyan; #CCCCCC is light gray, not white.
            if (s < 25)
                return l >= 90 ? "white" : l <= 15 ? "black" : l >= 65 ? "light gray" : l <= 35 ? "dark gray" : "gray";

            string hue =
                // #FF3D00 (hue 14), the gradient dot's overbought end, is red to the eye.
                h < 15 || h >= 345 ? "red" :
                h < 42  ? "orange" :
                h < 70  ? "yellow" :
                h < 160 ? "green" :
                h < 182 ? "teal" :
                h < 200 ? "cyan" :
                h < 255 ? "blue" :
                h < 300 ? "purple" :
                h < 320 ? "magenta" :
                // #E91E63 (Material pink, hue 340) is "pink" to the eye, not red.
                "pink";
            // Dark orange reads as brown to most people; say so rather than "dark orange".
            if (hue == "orange" && l < 35) return "brown";   // #8B4513 (saddle brown) is at 31%
            if (l < 30) return "dark " + hue;
            if (l > 75 && hue != "pink") return "light " + hue;   // #EF9A9A at 77%: light red
            return hue;
        }

        internal static string Capitalise(string phrase) => char.ToUpperInvariant(phrase[0]) + phrase[1..];
    }
}
