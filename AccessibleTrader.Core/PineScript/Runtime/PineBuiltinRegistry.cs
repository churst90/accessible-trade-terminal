using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public readonly struct PineCallContext
{
    internal PineCallContext(
        PineRunContext run,
        object? state,
        PineBuiltinOverload? overload,
        PineValueType? resultType,
        PineValueType?[] argumentTypes,
        int plotId,
        int levelId = -1)
    {
        Run = run;
        State = state;
        Overload = overload;
        ResultType = resultType;
        ArgumentTypes = argumentTypes;
        PlotId = plotId;
        LevelId = levelId;
    }

    internal PineRunContext Run { get; }
    internal object? State { get; }
    internal PineBuiltinOverload? Overload { get; }
    internal PineValueType? ResultType { get; }
    internal PineValueType?[] ArgumentTypes { get; }
    internal int PlotId { get; }
    internal int LevelId { get; }

    public int Version => Run.Version;
    public PineRuntimeOptions Options => Run.Options;
    public int BarIndex => Run.BarIndex;
    public PineBar Bar => Run.CurrentBar;
}

internal sealed class PineBuiltinImpl
{
    public required string Name { get; init; }
    public bool Stateful { get; init; }
    public Func<object>? CreateState { get; init; }
    public required Func<PineCallContext, PineValue[], PineValue> InvokeArray { get; init; }
}

public static partial class PineBuiltinRegistry
{
    private static readonly Dictionary<string, PineBuiltinImpl> Registry = new(StringComparer.Ordinal);

    static PineBuiltinRegistry()
    {
        RegisterCore();
        RegisterArrays();
        RegisterMaps();
        RegisterMatrices();
        RegisterTa();
        RegisterLibraryMathColor();
        RegisterLibraryOutput();
        RegisterLibraryTaCore();
        RegisterLibraryTaOsc();
        RegisterLibraryTaWindows();
        RegisterLibraryTaTrend();
        RegisterLibraryStrings();
        RegisterLibraryArrays();
        RegisterLibraryMatrices();
        RegisterLibraryTime();
        RegisterLibraryGlobals();
        RegisterLibraryInputs();
    }

    public static bool Has(string name) => Registry.ContainsKey(name);
    internal static PineBuiltinImpl? Find(string name) =>
        Registry.TryGetValue(name, out var impl) ? impl : null;

    private static void Register(string name, Func<PineCallContext, PineValue[], PineValue> invoke,
        bool stateful = false, Func<object>? createState = null)
    {
        Registry[name] = new PineBuiltinImpl
        {
            Name = name,
            Stateful = stateful,
            CreateState = createState,
            InvokeArray = invoke,
        };
    }

    internal static PineValue Invoke(PineBuiltinImpl impl, in PineCallContext ctx, PineValue[] args)
    {
        return impl.InvokeArray(ctx, args);
    }

    private static PineValueType? ArgType(in PineCallContext ctx, int index) =>
        index >= 0 && index < ctx.ArgumentTypes.Length ? ctx.ArgumentTypes[index] : null;

    private static bool IsNa(in PineCallContext ctx, int index, PineValue value) =>
        PineOps.IsNa(value, ArgType(ctx, index));

    private static bool Present(PineValue[] args, int index, out PineValue value)
    {
        if (index >= 0 && index < args.Length && !args[index].IsMissing)
        {
            value = args[index];
            return true;
        }
        value = PineValue.Na;
        return false;
    }

    private static double NumberOrNa(PineValue[] args, int index) =>
        Present(args, index, out var value) ? value.Number : double.NaN;

    private static int IntParam(PineValue[] args, int index, int fallback)
    {
        if (!Present(args, index, out var value)) return fallback;
        if (double.IsNaN(value.Number)) return fallback;
        return (int)Math.Truncate(value.Number);
    }

    private static int ParameterIndex(in PineCallContext ctx, string name, int fallback)
    {
        var overload = ctx.Overload;
        if (overload is null) return fallback;
        for (int i = 0; i < overload.Parameters.Count; i++)
        {
            if (overload.Parameters[i].Name == name) return i;
        }
        return fallback;
    }

    private static void RegisterCore()
    {
        Register("na", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            return PineValue.BoolValue(IsNa(ctx, 0, value));
        });

        Register("nz", (ctx, args) =>
        {
            if (!Present(args, 0, out var source)) return PineValue.Na;
            if (!IsNa(ctx, 0, source)) return source;
            if (Present(args, 1, out var replacement)) return replacement;
            var kind = PineOps.KindOf(ctx.ResultType);
            return kind switch
            {
                PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Color => PineValue.NumberValue(0),
                PineTypeKind.Bool => PineValue.BoolValue(false),
                PineTypeKind.String => PineValue.StringValue(string.Empty),
                _ => PineValue.Na,
            };
        });

        // History depth here is the one MaxHistory budget, not a buffer per series, so the size asked for changes nothing.
        Register("max_bars_back", (ctx, args) => PineValue.Na);
        Register("fixnan", (ctx, args) =>
        {
            var state = (FixnanState)ctx.State!;
            if (!Present(args, 0, out var source)) return state.HasValue ? state.Last : PineOps.Default(ctx.ResultType, ctx.Version);
            if (!IsNa(ctx, 0, source))
            {
                state.SetCurrent(source);
                return source;
            }
            return state.HasValue ? state.Last : PineOps.Default(ctx.ResultType, ctx.Version);
        }, stateful: true, createState: () => new FixnanState());

        Register("runtime.error", (ctx, args) =>
        {
            string message = Present(args, 0, out var value)
                ? value.AsString ?? "na"
                : "runtime dot error was called with no message";
            throw new PineRuntimeException(PineErrorCodes.ScriptError, message);
        });

        Register("int", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            return PineOps.TruncateToInt(value, ArgType(ctx, 0));
        });

        Register("float", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            return PineOps.ToFloat(value, ArgType(ctx, 0));
        });

        Register("bool", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            return PineOps.ToBool(value, ArgType(ctx, 0), ctx.Version);
        });

        // color(x) and string(x) only accept a colour or string (or na), so the value passes through.
        Register("color", (ctx, args) => Present(args, 0, out var value) ? value : PineValue.Na);
        Register("string", (ctx, args) => Present(args, 0, out var value) ? value : PineValue.Na);

        RegisterMath();
        RegisterStrings();
        RegisterInputs();
        RegisterOutputs();
    }

    private static void RegisterMath()
    {
        Register("math.abs", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value)) return PineValue.Na;
            return PineValue.NumberValue(Math.Abs(value.Number));
        });
        Register("math.max", (ctx, args) => MaxMin(ctx, args, true));
        Register("math.min", (ctx, args) => MaxMin(ctx, args, false));
        Register("math.round", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value)) return PineValue.Na;
            int precision = IntParam(args, 1, 0);
            return PineOps.Round(value.Number, precision);
        });
        Register("math.floor", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value)) return PineValue.Na;
            return PineValue.NumberValue(Math.Floor(value.Number));
        });
        Register("math.ceil", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value)) return PineValue.Na;
            return PineValue.NumberValue(Math.Ceiling(value.Number));
        });
        Register("math.sqrt", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value)) return PineValue.Na;
            return PineValue.NumberValue(Math.Sqrt(value.Number));
        });
        Register("math.pow", (ctx, args) =>
        {
            if (!Present(args, 0, out var baseValue) || !Present(args, 1, out var exponent)) return PineValue.Na;
            if (IsNa(ctx, 0, baseValue) || IsNa(ctx, 1, exponent)) return PineValue.Na;
            return PineValue.NumberValue(Math.Pow(baseValue.Number, exponent.Number));
        });
        Register("math.sign", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value)) return PineValue.Na;
            return PineValue.NumberValue(value.Number > 0 ? 1 : value.Number < 0 ? -1 : 0);
        });
        Register("math.log", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.Na;
            if (IsNa(ctx, 0, value) || value.Number <= 0) return PineValue.Na;
            return PineValue.NumberValue(Math.Log(value.Number));
        });
    }

    private static PineValue MaxMin(in PineCallContext ctx, PineValue[] args, bool max)
    {
        bool any = false;
        double result = max ? double.NegativeInfinity : double.PositiveInfinity;
        for (int i = 0; i < args.Length; i++)
        {
            if (!Present(args, i, out var value)) continue;
            any = true;
            if (IsNa(ctx, i, value)) return PineValue.Na;
            result = max ? Math.Max(result, value.Number) : Math.Min(result, value.Number);
        }
        return any ? PineValue.NumberValue(result) : PineValue.Na;
    }

    private static void RegisterStrings()
    {
        Register("str.length", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.NumberValue(0);
            string s = value.AsString ?? string.Empty;
            return PineValue.NumberValue(s.Length);
        });
        Register("str.tostring", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.StringValue("na");
            var kind = PineOps.KindOf(ArgType(ctx, 0));
            if (kind == PineTypeKind.String)
                return PineValue.StringValue(value.AsString ?? string.Empty);
            if (kind is PineTypeKind.Enum or PineTypeKind.AnyEnum)
                return PineValue.StringValue(value.Reference is PineEnumValue enumValue ? enumValue.Title : "na");
            if (kind == PineTypeKind.Bool)
                return PineValue.StringValue(double.IsNaN(value.Number) ? "na" : value.Number != 0 ? "true" : "false");
            if (double.IsNaN(value.Number)) return PineValue.StringValue("NaN");
            if (value.Number == Math.Truncate(value.Number) && Math.Abs(value.Number) < 1e15)
                return PineValue.StringValue(((long)value.Number).ToString(System.Globalization.CultureInfo.InvariantCulture));
            return PineValue.StringValue(value.Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        });
    }

    private static void RegisterInputs()
    {
        foreach (string name in new[]
                 {
                     "input", "input.int", "input.float", "input.bool", "input.string", "input.source",
                     "input.enum",
                 })
        {
            Register(name, (ctx, args) =>
            {
                int titleIndex = ParameterIndex(ctx, "title", 1);
                string? title = null;
                if (Present(args, titleIndex, out var titleValue))
                    title = titleValue.AsString;
                var overrides = ctx.Options.InputOverrides;
                if (title is not null && overrides is not null && overrides.TryGetValue(title, out var raw))
                {
                    var converted = ConvertOverride(raw, ctx.ResultType, ctx.Version);
                    if (converted is { } value) return value;
                }
                if (Present(args, 0, out var defval)) return defval;
                return PineOps.Default(ctx.ResultType, ctx.Version);
            });
        }
    }

    private static PineValue? ConvertOverride(object? raw, PineValueType? resultType, int version)
    {
        if (raw is PineValue pine) return pine;
        var kind = PineOps.KindOf(resultType);
        switch (raw)
        {
            case bool b:
                return kind == PineTypeKind.Bool ? PineValue.BoolValue(b) : PineValue.NumberValue(b ? 1 : 0);
            case string s:
                return kind == PineTypeKind.String ? PineValue.StringValue(s) : PineValue.StringValue(s);
            case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                double d = Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture);
                return PineValue.NumberValue(d);
            default:
                return null;
        }
    }

    private static void RegisterOutputs()
    {
        Register("indicator", (ctx, args) =>
        {
            int titleIndex = ParameterIndex(ctx, "title", 0);
            if (Present(args, titleIndex, out var title))
                ctx.Run.IndicatorTitle = title.AsString;
            int shortIndex = ParameterIndex(ctx, "shorttitle", 1);
            if (Present(args, shortIndex, out var shortTitle))
                ctx.Run.IndicatorShortTitle = shortTitle.AsString;
            int formatIndex = ParameterIndex(ctx, "format", 3);
            if (Present(args, formatIndex, out var format))
                ctx.Run.IndicatorFormat = ConstantSuffix(format, "format.");
            int precisionIndex = ParameterIndex(ctx, "precision", 4);
            if (Present(args, precisionIndex, out var precision) && !double.IsNaN(precision.Number))
                ctx.Run.IndicatorPrecision = (int)Math.Truncate(precision.Number);
            int overlayIndex = ParameterIndex(ctx, "overlay", 2);
            if (Present(args, overlayIndex, out var overlay))
                ctx.Run.Overlay = PineOps.Truthy(overlay);
            int maxBarsIndex = ParameterIndex(ctx, "max_bars_back", 6);
            if (Present(args, maxBarsIndex, out var maxBars) && !double.IsNaN(maxBars.Number))
                ctx.Run.MaxBarsBack = (int)Math.Truncate(maxBars.Number);
            return PineValue.Na;
        });
    }

    internal static PineValue IntToValue(int i) => PineValue.NumberValue(i);
}

internal sealed class FixnanState : IPineRollbackState, IPineBarState
{
    // The last committed non-na value; a call on this bar sees only earlier bars (see IPineBarState).
    public PineValue Last;
    public bool HasValue;
    private bool _pending;
    private PineValue _pendingValue;

    public void SetCurrent(PineValue value)
    {
        _pending = true;
        _pendingValue = value;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        Last = _pendingValue;
        HasValue = true;
        _pending = false;
    }

    public object Snapshot() => new FixnanState
    {
        Last = Last, HasValue = HasValue, _pending = _pending, _pendingValue = _pendingValue,
    };

    public void Restore(object snapshot)
    {
        var other = (FixnanState)snapshot;
        Last = other.Last;
        HasValue = other.HasValue;
        _pending = other._pending;
        _pendingValue = other._pendingValue;
    }
}
