using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal readonly record struct PineColour(byte R, byte G, byte B, byte A)
{
    public uint ToArgb() => ((uint)A << 24) | ((uint)R << 16) | ((uint)G << 8) | B;

    public int Transparency() => (int)Math.Round((255 - A) * 100.0 / 255.0,
        MidpointRounding.AwayFromZero);

    public static PineColour FromArgb(uint argb) => new(
        (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    public static PineColour FromChannels(double r, double g, double b, double transparency)
    {
        double clamped = Math.Clamp(transparency, 0, 100);
        byte a = (byte)Math.Clamp(Math.Round((100 - clamped) * 255 / 100.0,
            MidpointRounding.AwayFromZero), 0, 255);
        return new PineColour(
            (byte)Math.Clamp(Math.Truncate(r), 0, 255),
            (byte)Math.Clamp(Math.Truncate(g), 0, 255),
            (byte)Math.Clamp(Math.Truncate(b), 0, 255),
            a);
    }
}

internal sealed class RandomState : IPineRollbackState
{
    public bool Seeded;
    public ulong Rng;
    public long Seed;

    public void SeedWith(long seed)
    {
        Seeded = true;
        Seed = seed;
        ulong x = (ulong)seed + 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        Rng = x ^ (x >> 31);
        if (Rng == 0) Rng = 0x2545F4914F6CDD1DUL;
    }

    public double Next()
    {
        Rng ^= Rng >> 12;
        Rng ^= Rng << 25;
        Rng ^= Rng >> 27;
        ulong result = Rng * 0x2545F4914F6CDD1DUL;
        return (result >> 11) * (1.0 / 9007199254740992.0);
    }

    public object Snapshot() => new RandomState { Seeded = Seeded, Rng = Rng, Seed = Seed };

    public void Restore(object snapshot)
    {
        var other = (RandomState)snapshot;
        Seeded = other.Seeded;
        Rng = other.Rng;
        Seed = other.Seed;
    }
}

public static partial class PineBuiltinRegistry
{
    private static readonly Dictionary<string, double> MathConstants = new(StringComparer.Ordinal)
    {
        ["math.pi"] = 3.1415926535897932,
        ["math.e"] = 2.7182818284590452,
        ["math.phi"] = 1.6180339887498948,
        ["math.rphi"] = 0.6180339887498948,
    };

    private static readonly Dictionary<string, uint> ColourConstants = new(StringComparer.Ordinal)
    {
        ["color.aqua"] = 0xFF00BCD4,
        ["color.black"] = 0xFF363A45,
        ["color.blue"] = 0xFF2962FF,
        ["color.fuchsia"] = 0xFFE040FB,
        ["color.gray"] = 0xFF787B86,
        ["color.green"] = 0xFF4CAF50,
        ["color.lime"] = 0xFF00E676,
        ["color.maroon"] = 0xFF880E4F,
        ["color.navy"] = 0xFF311B92,
        ["color.olive"] = 0xFF808000,
        ["color.orange"] = 0xFFFF9800,
        ["color.purple"] = 0xFF9C27B0,
        ["color.red"] = 0xFFF23645,
        ["color.silver"] = 0xFFB2B5BE,
        ["color.teal"] = 0xFF089981,
        ["color.white"] = 0xFFFFFFFF,
        ["color.yellow"] = 0xFFFDD835,
    };

    /// <summary>The name of a Pine colour constant whose RGB exactly matches <paramref name="argb"/>
    /// (alpha ignored), or null. Used by speech so Pine's own colour words are spoken.</summary>
    public static string? TryColourConstantName(uint argb)
    {
        uint rgb = argb & 0x00FFFFFF;
        foreach (var kv in ColourConstants)
            if ((kv.Value & 0x00FFFFFF) == rgb)
                return kv.Key.StartsWith("color.", StringComparison.Ordinal) ? kv.Key[6..] : kv.Key;
        return null;
    }

    private static readonly string[] OutputConstantPrefixes =
    {
        "shape.", "location.", "plot.", "hline.", "format.",
    };

    // display.* are TradingView's real bit flags (see PineDisplay), because scripts add and subtract them.
    private static readonly Dictionary<string, double> DisplayConstants = new(StringComparer.Ordinal)
    {
        ["display.none"] = (double)PineDisplay.None,
        ["display.pane"] = (double)PineDisplay.Pane,
        ["display.data_window"] = (double)PineDisplay.DataWindow,
        ["display.price_scale"] = (double)PineDisplay.PriceScale,
        ["display.status_line"] = (double)PineDisplay.StatusLine,
        ["display.pine_screener"] = (double)PineDisplay.PineScreener,
        ["display.all"] = (double)PineDisplay.All,
    };

    // Declared before ExtraStringConstants, which reads it while the class starts up.
    private static readonly Dictionary<string, string> DrawingStringConstants = new(StringComparer.Ordinal)
    {
        ["xloc.bar_index"] = "bi", ["xloc.bar_time"] = "bt",
        ["yloc.price"] = "pr", ["yloc.abovebar"] = "ab", ["yloc.belowbar"] = "bl",
        ["extend.none"] = "n", ["extend.left"] = "l", ["extend.right"] = "r", ["extend.both"] = "b",
        ["line.style_solid"] = "sol", ["line.style_dotted"] = "dot", ["line.style_dashed"] = "dsh",
        ["line.style_arrow_left"] = "al", ["line.style_arrow_right"] = "ar", ["line.style_arrow_both"] = "ab",
        ["label.style_none"] = "n", ["label.style_xcross"] = "xcr", ["label.style_cross"] = "cr",
        ["label.style_triangleup"] = "tup", ["label.style_triangledown"] = "tdn", ["label.style_flag"] = "flg",
        ["label.style_circle"] = "cir", ["label.style_arrowup"] = "aup", ["label.style_arrowdown"] = "adn",
        ["label.style_label_up"] = "lup", ["label.style_label_down"] = "ldn",
        ["label.style_label_left"] = "llf", ["label.style_label_right"] = "lrg",
        ["label.style_label_lower_left"] = "llwlf", ["label.style_label_lower_right"] = "llwrg",
        ["label.style_label_upper_left"] = "luplf", ["label.style_label_upper_right"] = "luprg",
        ["label.style_label_center"] = "lcn", ["label.style_square"] = "sq", ["label.style_diamond"] = "dia",
        ["label.style_text_outline"] = "to",
        ["text.wrap_auto"] = "auto", ["text.wrap_none"] = "none",
        ["font.family_default"] = "default", ["font.family_monospace"] = "monospace",
    };

    private static readonly Dictionary<string, string> ExtraStringConstants = BuildStringConstants();
    private static readonly Dictionary<string, double> ExtraNumberConstants = new(StringComparer.Ordinal)
    {
        ["dayofweek.sunday"] = 1, ["dayofweek.monday"] = 2, ["dayofweek.tuesday"] = 3,
        ["dayofweek.wednesday"] = 4, ["dayofweek.thursday"] = 5, ["dayofweek.friday"] = 6,
        ["dayofweek.saturday"] = 7,
        ["aggressor.buy"] = 1, ["aggressor.sell"] = 2,
        ["order.ascending"] = 0, ["order.descending"] = 1,
    };

    private static Dictionary<string, string> BuildStringConstants()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["session.regular"] = "regular",
            ["session.extended"] = "extended",
            ["strategy.long"] = "long",
            ["strategy.short"] = "short",
            ["strategy.direction.long"] = "long",
            ["strategy.direction.short"] = "short",
            ["strategy.direction.all"] = "all",
            ["strategy.fixed"] = "fixed",
            ["strategy.cash"] = "cash",
            ["strategy.percent_of_equity"] = "percent_of_equity",
            ["strategy.commission.percent"] = "percent",
            ["strategy.commission.cash_per_contract"] = "cash_per_contract",
            ["strategy.commission.cash_per_order"] = "cash_per_order",
            ["strategy.oca.none"] = "none",
            ["strategy.oca.cancel"] = "cancel",
            ["strategy.oca.reduce"] = "reduce",
            // alert() frequencies. TradingView's own strings for these are not published;
            // only these three names are ever compared.
            ["alert.freq_all"] = "all",
            ["alert.freq_once_per_bar"] = "once_per_bar",
            ["alert.freq_once_per_bar_close"] = "once_per_bar_close",
            // request.security's options. Only these names are compared.
            ["barmerge.gaps_off"] = "gaps_off",
            ["barmerge.gaps_on"] = "gaps_on",
            ["barmerge.lookahead_off"] = "lookahead_off",
            ["barmerge.lookahead_on"] = "lookahead_on",
            // ticker.new and ticker.modify's options, as their ticker ids spell them.
            ["adjustment.none"] = "none",
            ["adjustment.splits"] = "splits",
            ["adjustment.dividends"] = "dividends",
            ["backadjustment.on"] = "on",
            ["backadjustment.off"] = "off",
            ["backadjustment.inherit"] = "inherit",
            ["settlement_as_close.on"] = "on",
            ["settlement_as_close.off"] = "off",
            ["settlement_as_close.inherit"] = "inherit",
        };
        // Drawing constants carry TradingView's own strings (probed 2026-12-25), because scripts compare
        // them and print them.
        foreach (var pair in DrawingStringConstants) map[pair.Key] = pair.Value;
        foreach (string name in PineBuiltins.Instance.Constants.Keys)
        {
            if (name.StartsWith("currency.", StringComparison.Ordinal))
                map[name] = name["currency.".Length..];
            else if (name.StartsWith("size.", StringComparison.Ordinal))
                map[name] = name["size.".Length..];
            else if (name.StartsWith("position.", StringComparison.Ordinal))
                map[name] = name["position.".Length..];
            else if (name.StartsWith("text.align_", StringComparison.Ordinal))
                map[name] = name["text.align_".Length..];
        }
        return map;
    }

    private static readonly Lazy<Dictionary<string, int>> OtherConstantIds = new(() =>
    {
        var names = PineBuiltins.Instance.Constants.Keys
            .Where(n => OutputConstantPrefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal)))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++) ids[names[i]] = i + 1;
        return ids;
    });

    internal static bool IsSupportedConstant(string name) =>
        MathConstants.ContainsKey(name) || ColourConstants.ContainsKey(name) ||
        OtherConstantIds.Value.ContainsKey(name) || ExtraStringConstants.ContainsKey(name) ||
        ExtraNumberConstants.ContainsKey(name) || DisplayConstants.ContainsKey(name);

    internal static PineValue ConstantValue(string name)
    {
        if (MathConstants.TryGetValue(name, out double number)) return PineValue.NumberValue(number);
        if (ColourConstants.TryGetValue(name, out uint argb)) return PineValue.ColourValue(argb);
        if (OtherConstantIds.Value.TryGetValue(name, out int id)) return PineValue.NumberValue(id);
        if (ExtraStringConstants.TryGetValue(name, out string? text)) return PineValue.StringValue(text);
        if (ExtraNumberConstants.TryGetValue(name, out double extra)) return PineValue.NumberValue(extra);
        if (DisplayConstants.TryGetValue(name, out double flags)) return PineValue.NumberValue(flags);
        return PineValue.Na;
    }

    internal static string? ConstantNameForValue(double value)
    {
        foreach (var pair in OtherConstantIds.Value)
            if (pair.Value == value) return pair.Key;
        foreach (var pair in ExtraNumberConstants)
            if (pair.Value == value) return pair.Key;
        return null;
    }

    // The constant's name without its prefix ("histogram" for plot.style_histogram), or null when the
    // value is not one of that family.
    internal static string? ConstantSuffix(PineValue value, string prefix)
    {
        if (value.IsMissing) return null;
        if (value.Reference is string text)
        {
            foreach (var pair in ExtraStringConstants)
                if (pair.Value == text && pair.Key.StartsWith(prefix, StringComparison.Ordinal))
                    return pair.Key[prefix.Length..];
            return null;
        }
        if (double.IsNaN(value.Number)) return null;
        foreach (var pair in OtherConstantIds.Value)
            if (pair.Value == value.Number && pair.Key.StartsWith(prefix, StringComparison.Ordinal))
                return pair.Key[prefix.Length..];
        return null;
    }

    internal static PineColour DecodeColour(PineValue value)
    {
        if (value.Reference is PineColour colour) return colour;
        return PineColour.FromArgb((uint)value.Number);
    }

    private static PineValue EncodeColour(PineColour colour) =>
        new(colour.ToArgb(), colour);

    private static void RegisterLibraryMathColor()
    {
        Register("math.acos", (ctx, args) => Unary(args, Math.Acos));
        Register("math.asin", (ctx, args) => Unary(args, Math.Asin));
        Register("math.atan", (ctx, args) => Unary(args, Math.Atan));
        Register("math.cos", (ctx, args) => Unary(args, Math.Cos));
        Register("math.sin", (ctx, args) => Unary(args, Math.Sin));
        Register("math.tan", (ctx, args) => Unary(args, Math.Tan));
        Register("math.exp", (ctx, args) => Unary(args, Math.Exp));
        Register("math.todegrees", (ctx, args) => Unary(args, x => x * 180.0 / Math.PI));
        Register("math.toradians", (ctx, args) => Unary(args, x => x * Math.PI / 180.0));
        Register("math.log10", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value) || value.Number <= 0) return PineValue.Na;
            return PineValue.NumberValue(Math.Log10(value.Number));
        });
        Register("math.round_to_mintick", (ctx, args) =>
        {
            if (!Present(args, 0, out var value) || IsNa(ctx, 0, value)) return PineValue.Na;
            double tick = ctx.Options.MinTick;
            if (double.IsNaN(tick) || tick <= 0 || double.IsInfinity(tick)) return PineValue.Na;
            return PineValue.NumberValue(
                Math.Round(value.Number / tick, MidpointRounding.AwayFromZero) * tick);
        });
        Register("math.avg", (ctx, args) =>
        {
            double sum = 0;
            int count = 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (!Present(args, i, out var value)) continue;
                if (IsNa(ctx, i, value)) return PineValue.Na;
                sum += value.Number;
                count++;
            }
            return count == 0 ? PineValue.Na : PineValue.NumberValue(sum / count);
        });
        Register("math.sum", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            double sum = SumOfLast(state, source, length);
            return double.IsNaN(sum) ? PineValue.Na : PineValue.NumberValue(sum);
        }, stateful: true, createState: () => new NonNaState());
        Register("math.random", (ctx, args) =>
        {
            var state = (RandomState)ctx.State!;
            if (!state.Seeded)
            {
                long seed = 1;
                if (Present(args, 2, out var seedValue) && !double.IsNaN(seedValue.Number))
                    seed = (long)Math.Truncate(seedValue.Number);
                state.SeedWith(seed);
            }
            double min = Present(args, 0, out var minValue) && !double.IsNaN(minValue.Number) ? minValue.Number : 0;
            double max = Present(args, 1, out var maxValue) && !double.IsNaN(maxValue.Number) ? maxValue.Number : 1;
            if (double.IsNaN(min) || double.IsNaN(max) || max <= min) return PineValue.Na;
            return PineValue.NumberValue(min + state.Next() * (max - min));
        }, stateful: true, createState: () => new RandomState());

        Register("color.r", (ctx, args) => ColourPart(ctx, args, 0));
        Register("color.g", (ctx, args) => ColourPart(ctx, args, 1));
        Register("color.b", (ctx, args) => ColourPart(ctx, args, 2));
        Register("color.t", (ctx, args) => ColourPart(ctx, args, 3));
        Register("color.new", (ctx, args) =>
        {
            if (!Present(args, 0, out var colourValue) || IsNa(ctx, 0, colourValue)) return PineValue.Na;
            double transp = 0;
            if (Present(args, 1, out var transpValue))
            {
                if (double.IsNaN(transpValue.Number)) return PineValue.Na;
                transp = transpValue.Number;
                var qualifier = ArgType(ctx, 1)?.Qualifier;
                if (qualifier is null or PineQualifier.Const or PineQualifier.Simple)
                    transp = Math.Truncate(transp);
            }
            var colour = DecodeColour(colourValue);
            return EncodeColour(new PineColour(colour.R, colour.G, colour.B,
                PineColour.FromChannels(0, 0, 0, transp).A));
        });
        Register("color.rgb", (ctx, args) =>
        {
            if (!Present(args, 0, out var r) || !Present(args, 1, out var g) || !Present(args, 2, out var b))
                return PineValue.Na;
            if (double.IsNaN(r.Number) || double.IsNaN(g.Number) || double.IsNaN(b.Number))
                return PineValue.Na;
            double transp = 0;
            if (Present(args, 3, out var t))
            {
                if (double.IsNaN(t.Number)) return PineValue.Na;
                transp = t.Number;
            }
            return EncodeColour(PineColour.FromChannels(r.Number, g.Number, b.Number, transp));
        });
        Register("color.from_gradient", (ctx, args) =>
        {
            if (!Present(args, 0, out var value) || !Present(args, 1, out var bottom) ||
                !Present(args, 2, out var top) || !Present(args, 3, out var bottomColour) ||
                !Present(args, 4, out var topColour))
                return PineValue.Na;
            bool bottomNa = IsNa(ctx, 3, bottomColour);
            bool topNa = IsNa(ctx, 4, topColour);
            if (bottomNa && topNa) return PineValue.Na;
            // Checked on TradingView: an na value or a flat range gives transparent black, and an na colour
            // counts as the other colour fully transparent, so its own end comes out transparent black.
            var clear = new PineColour(0, 0, 0, 0);
            if (double.IsNaN(value.Number)) return EncodeColour(clear);
            if (double.IsNaN(bottom.Number) || double.IsNaN(top.Number)) return PineValue.Na;
            double span = top.Number - bottom.Number;
            if (span == 0) return EncodeColour(clear);
            double ratio = Math.Clamp((value.Number - bottom.Number) / span, 0.0, 1.0);
            var to = topNa ? default : DecodeColour(topColour);
            var from = bottomNa ? new PineColour(to.R, to.G, to.B, 0) : DecodeColour(bottomColour);
            if (topNa) to = new PineColour(from.R, from.G, from.B, 0);
            // Channels mix weighted by each end's alpha as a fraction, then truncate; this fits every captured
            // point but one: at exactly a third of the way TradingView is one lower on some channels
            // (174 for 175), a rounding not found.
            double w0 = from.A / 255.0 * (1 - ratio);
            double w1 = to.A / 255.0 * ratio;
            double alpha = w0 + w1;
            if (alpha <= 0) return EncodeColour(clear);
            byte Mix(byte a, byte b) => (byte)Math.Clamp(Math.Truncate((a * w0 + b * w1) / alpha), 0, 255);
            // Alpha mixes on the 0 to 255 scale (probe o1: two opaque ends give 254 where
            // (1 - ratio) * 255 + ratio * 255 rounds below 255).
            double alphaByte = from.A * (1 - ratio) + to.A * ratio;
            return EncodeColour(new PineColour(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B),
                (byte)Math.Clamp(Math.Truncate(alphaByte), 0, 255)));
        });
    }

    private static PineValue Unary(PineValue[] args, Func<double, double> function)
    {
        if (!Present(args, 0, out var value)) return PineValue.Na;
        if (double.IsNaN(value.Number)) return PineValue.Na;
        double result = function(value.Number);
        return double.IsNaN(result) ? PineValue.Na : PineValue.NumberValue(result);
    }

    private static PineValue ColourPart(in PineCallContext ctx, PineValue[] args, int part)
    {
        if (!Present(args, 0, out var value) || IsNa(ctx, 0, value)) return PineValue.Na;
        var colour = DecodeColour(value);
        return part switch
        {
            0 => PineValue.NumberValue(colour.R),
            1 => PineValue.NumberValue(colour.G),
            2 => PineValue.NumberValue(colour.B),
            _ => PineValue.NumberValue(colour.Transparency()),
        };
    }

    // The sum of the last length non-na values, the current call's value included when it is not na.
    internal static double SumOfLast(NonNaState state, double current, int length)
    {
        if (length <= 0) return double.NaN;
        bool currentValid = !double.IsNaN(current);
        int available = state.Values.Count + (currentValid ? 1 : 0);
        if (available < length) return double.NaN;
        double sum = currentValid ? current : 0;
        int need = currentValid ? length - 1 : length;
        int index = state.Values.Count - 1;
        for (int i = 0; i < need; i++, index--) sum += state.Values[index];
        return sum;
    }
}
