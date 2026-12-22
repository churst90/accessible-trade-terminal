using System.Globalization;
using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

// What lowering knows about one input call before the script runs: its id (in_0, in_1, ... in source
// order, as TradingView numbers them), its kind, the name an untitled input takes (the variable it is
// assigned to, else the function it is in, else "untitled"), the enum members it can choose from and
// the bar series its source default names.
internal sealed class PineInputSite
{
    public required int Id { get; init; }
    public required string Kind { get; init; }
    public required string FallbackName { get; init; }
    public required int Line { get; init; }
    public IReadOnlyList<PineEnumValue>? EnumMembers { get; set; }
    public string? SourceDefault { get; init; }
    public string? EnumName { get; init; }
}

// One input as the script declared it, recorded the first time the call runs. Values are plain:
// numbers are double, bools bool, colours "#RRGGBBAA", sources and enums their names as text, times
// epoch milliseconds. Overrides go in PineRuntimeOptions.InputOverrides under Key.
public sealed record PineInputInfo
{
    public required int Id { get; init; }
    public string Key => PineInputs.KeyFor(Id);
    public required string Kind { get; init; }
    public string? Title { get; init; }
    public required string Name { get; init; }
    public object? DefaultValue { get; init; }
    public double? MinValue { get; init; }
    public double? MaxValue { get; init; }
    public double? Step { get; init; }
    public IReadOnlyList<string>? Options { get; init; }
    public string? Group { get; init; }
    public string? Inline { get; init; }
    public string? Tooltip { get; init; }
    public bool Confirm { get; init; }
    public bool Active { get; init; } = true;
    public int Line { get; init; }
}

public static class PineInputs
{
    public const string KeyPrefix = "in_";

    public static string KeyFor(int id) => KeyPrefix + id.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<string> SourceNames { get; } =
        new[] { "open", "high", "low", "close", "hl2", "hlc3", "hlcc4", "ohlc4", "volume" };

    internal static bool IsInputFunction(string? name) => name is "input" or "input.int" or "input.float"
        or "input.bool" or "input.string" or "input.source" or "input.enum" or "input.color"
        or "input.price" or "input.session" or "input.symbol" or "input.text_area" or "input.time"
        or "input.timeframe";

    // input.* names map to their kind; plain input() takes the kind of its default.
    internal static string KindFor(string function, PineTypeKind defaultKind, bool defaultIsBarSeries)
    {
        if (function != "input") return function["input.".Length..];
        if (defaultIsBarSeries) return "source";
        return defaultKind switch
        {
            PineTypeKind.Int => "int",
            PineTypeKind.Bool => "bool",
            PineTypeKind.String => "string",
            PineTypeKind.Color => "color",
            _ => "float",
        };
    }

    public static string ColourText(uint argb)
    {
        var c = PineColour.FromArgb(argb);
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
    }

    // "#RRGGBB" (opaque) or "#RRGGBBAA".
    public static bool TryParseColour(string? text, out uint argb)
    {
        argb = 0;
        if (text is null) return false;
        string hex = text.Trim();
        if (hex.StartsWith('#')) hex = hex[1..];
        if (hex.Length is not (6 or 8) ||
            !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint raw))
            return false;
        uint rgb = hex.Length == 6 ? raw : raw >> 8;
        uint alpha = hex.Length == 6 ? 0xFF : raw & 0xFF;
        argb = (alpha << 24) | rgb;
        return true;
    }
}

public static partial class PineBuiltinRegistry
{
    private sealed class InputState
    {
        public bool Resolved;
        public PineValue Value;
        public PineBarSeriesKind? Source;
    }

    private static void RegisterLibraryInputs()
    {
        foreach (string name in new[]
                 {
                     "input", "input.int", "input.float", "input.bool", "input.string",
                     "input.source", "input.enum", "input.color", "input.price", "input.session",
                     "input.symbol", "input.text_area", "input.time", "input.timeframe",
                 })
        {
            Register(name, (ctx, args) => Input(ctx, args), stateful: true, createState: () => new InputState());
        }
    }

    // An input is a constant: resolved once (an override by id, then by title, else the default) and
    // recorded for the host. A source input re-reads its bar series on every bar.
    private static PineValue Input(in PineCallContext ctx, PineValue[] args)
    {
        var state = (InputState)ctx.State!;
        if (!state.Resolved)
        {
            state.Resolved = true;
            Present(args, 0, out var defval);
            var site = ctx.InputSite;
            string? title = StringArg(ctx, args, "title", 1);
            PineValue? chosen = null;
            var overrides = ctx.Options.InputOverrides;
            if (overrides is not null && site is not null)
            {
                if (overrides.TryGetValue(PineInputs.KeyFor(site.Id), out var raw) ||
                    (title is not null && overrides.TryGetValue(title, out raw)))
                    chosen = ConvertInput(raw, site, ctx.ResultType, out state.Source);
            }
            if (chosen is null && site is { Kind: "source", SourceDefault: { } sourceName } &&
                PineRunContext.TryBarSeriesName(sourceName, out var sourceKind))
                state.Source = sourceKind;
            state.Value = chosen ?? (args.Length > 0 && !args[0].IsMissing
                ? defval : PineOps.Default(ctx.ResultType, ctx.Version));
            if (site is not null) ctx.Run.Runner.RecordInput(DescribeInput(ctx, args, site, title));
        }
        if (state.Source is { } kind) return ctx.Run.ReadBarSeries(kind, 0);
        return state.Value;
    }

    private static double? NumberArg(in PineCallContext ctx, PineValue[] args, string name)
    {
        int index = ParameterIndex(ctx, name, -1);
        return Present(args, index, out var value) && !double.IsNaN(value.Number) ? value.Number : null;
    }

    private static PineInputInfo DescribeInput(in PineCallContext ctx, PineValue[] args, PineInputSite site,
        string? title)
    {
        int optionsIndex = ParameterIndex(ctx, "options", -1);
        List<string>? options = null;
        if (site.EnumMembers is { } members)
            options = members.Select(m => m.Title).ToList();
        if (Present(args, optionsIndex, out var optionsValue) && optionsValue.Reference is PineValue[] items)
            options = items.Select(item => InputText(site, item)).ToList();
        int confirmIndex = ParameterIndex(ctx, "confirm", -1);
        int activeIndex = ParameterIndex(ctx, "active", -1);
        return new PineInputInfo
        {
            Id = site.Id,
            Kind = site.Kind,
            Title = title,
            Name = string.IsNullOrEmpty(title) ? site.FallbackName : title,
            DefaultValue = site.Kind == "source"
                ? site.SourceDefault
                : Present(args, 0, out var defval) ? InputPlain(site, defval) : null,
            MinValue = NumberArg(ctx, args, "minval"),
            MaxValue = NumberArg(ctx, args, "maxval"),
            Step = NumberArg(ctx, args, "step"),
            Options = options,
            Group = StringArg(ctx, args, "group", -1),
            Inline = StringArg(ctx, args, "inline", -1),
            Tooltip = StringArg(ctx, args, "tooltip", -1),
            Confirm = Present(args, confirmIndex, out var confirm) && confirm.Number == 1,
            Active = !Present(args, activeIndex, out var active) || double.IsNaN(active.Number) ||
                     active.Number != 0,
            Line = site.Line,
        };
    }

    private static object? InputPlain(PineInputSite site, PineValue value) => site.Kind switch
    {
        "bool" => double.IsNaN(value.Number) ? null : value.Number != 0,
        "color" => double.IsNaN(value.Number) ? null : PineInputs.ColourText((uint)value.Number),
        "enum" => (value.Reference as PineEnumValue)?.Title,
        "string" or "text_area" or "session" or "symbol" or "timeframe" => value.AsString,
        _ => double.IsNaN(value.Number) ? null : value.Number,
    };

    private static string InputText(PineInputSite site, PineValue value) => InputPlain(site, value) switch
    {
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        null => "na",
        var other => other.ToString() ?? "na",
    };

    // Turns a host value (number, bool, text) into the input's Pine value. Null when it does not fit,
    // so the script keeps its default.
    private static PineValue? ConvertInput(object? raw, PineInputSite site, PineValueType? resultType,
        out PineBarSeriesKind? source)
    {
        source = null;
        if (raw is PineValue pine) return pine;
        string? text = raw switch
        {
            string s => s,
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => null,
        };
        switch (site.Kind)
        {
            case "int" or "float" or "price" or "time":
            {
                double number;
                if (raw is bool flag) number = flag ? 1 : 0;
                else if (raw is IConvertible and not string)
                    number = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                else if (site.Kind == "time" && text is not null && PineTimeZones.ParseDateString(text) is { } ms)
                    number = ms;
                else if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                    return null;
                if (double.IsNaN(number) || double.IsInfinity(number)) return null;
                if (PineOps.KindOf(resultType) == PineTypeKind.Int || site.Kind == "int")
                    number = Math.Truncate(number);
                return PineValue.NumberValue(number);
            }
            case "bool":
                if (raw is bool b) return PineValue.BoolValue(b);
                if (bool.TryParse(text, out bool parsed)) return PineValue.BoolValue(parsed);
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
                    return PineValue.BoolValue(n != 0);
                return null;
            case "color":
                if (raw is uint u) return PineValue.ColourValue(u);
                if (raw is long or int && Convert.ToInt64(raw, CultureInfo.InvariantCulture) is >= 0 and <= uint.MaxValue)
                    return PineValue.ColourValue((uint)Convert.ToInt64(raw, CultureInfo.InvariantCulture));
                return PineInputs.TryParseColour(text, out uint argb) ? PineValue.ColourValue(argb) : null;
            case "enum":
                if (site.EnumMembers is not { } members || text is null) return null;
                var member = members.FirstOrDefault(m => m.Title == text) ??
                             members.FirstOrDefault(m => m.MemberName == text);
                return member is null ? null : PineValue.ReferenceValue(member);
            case "source":
                if (text is null || !PineRunContext.TryBarSeriesName(text, out var kind) || kind == PineBarSeriesKind.Time)
                    return null;
                source = kind;
                return PineValue.Na;
            default:
                return text is null ? null : PineValue.StringValue(text);
        }
    }
}
