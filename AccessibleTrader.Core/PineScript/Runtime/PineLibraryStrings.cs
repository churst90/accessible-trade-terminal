using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryStrings()
    {
        Register("str.length", (ctx, args) =>
        {
            if (!Present(args, 0, out var value)) return PineValue.NumberValue(0);
            return PineValue.NumberValue((value.AsString ?? string.Empty).Length);
        });
        Register("str.tostring", (ctx, args) => StrToString(ctx, args));
        Register("str.upper", (ctx, args) => StringUnary(args, 0, s => s.ToUpperInvariant()));
        Register("str.lower", (ctx, args) => StringUnary(args, 0, s => s.ToLowerInvariant()));
        Register("str.trim", (ctx, args) => StrTrim(args));
        Register("str.contains", (ctx, args) => StringBool(args, (a, b) => a.Contains(b, StringComparison.Ordinal)));
        Register("str.startswith", (ctx, args) => StringBool(args, (a, b) => a.StartsWith(b, StringComparison.Ordinal)));
        Register("str.endswith", (ctx, args) => StringBool(args, (a, b) => a.EndsWith(b, StringComparison.Ordinal)));
        Register("str.pos", (ctx, args) =>
        {
            if (!Present(args, 0, out var source) || !Present(args, 1, out var part)) return PineValue.Na;
            if (source.AsString is null || part.AsString is null) return PineValue.Na;
            int index = source.AsString.IndexOf(part.AsString, StringComparison.Ordinal);
            return index < 0 ? PineValue.Na : PineValue.NumberValue(index);
        });
        Register("str.substring", (ctx, args) => StrSubstring(args));
        Register("str.replace", (ctx, args) => StrReplace(args));
        Register("str.replace_all", (ctx, args) =>
        {
            if (!Present(args, 0, out var source) || !Present(args, 1, out var target) ||
                !Present(args, 2, out var replacement)) return PineValue.Na;
            if (source.AsString is null || target.AsString is null || replacement.AsString is null)
                return PineValue.Na;
            string text = source.AsString, needle = target.AsString, repl = replacement.AsString;
            if (needle.Length == 0) return PineValue.StringValue(text);
            if (repl.Length > needle.Length)
            {
                long found = 0;
                for (int at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0;
                     at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal)) found++;
                PineText.Check(text.Length + found * (repl.Length - needle.Length));
            }
            return PineValue.StringValue(text.Replace(needle, repl, StringComparison.Ordinal));
        });
        Register("str.split", (ctx, args) => StrSplit(ctx, args));
        Register("str.repeat", (ctx, args) => StrRepeat(args));
        Register("str.match", (ctx, args) =>
        {
            if (!Present(args, 0, out var source) || !Present(args, 1, out var pattern)) return PineValue.Na;
            if (source.AsString is null || pattern.AsString is null) return PineValue.Na;
            try
            {
                var match = Regex.Match(source.AsString, pattern.AsString, RegexOptions.None, PatternTimeLimit);
                return PineValue.StringValue(match.Success ? match.Value : string.Empty);
            }
            catch (RegexMatchTimeoutException)
            {
                throw new PineRuntimeException(PineErrorCodes.PatternTooSlow,
                    "str.match gave up after " + PineTimeWords.Amount(PatternTimeLimit) +
                    " on this pattern, which tries too many ways to match");
            }
            catch (ArgumentException)
            {
                return PineValue.StringValue(string.Empty);
            }
        });
        Register("str.tonumber", (ctx, args) =>
        {
            if (!Present(args, 0, out var source) || source.AsString is null) return PineValue.Na;
            string text = source.AsString.Trim();
            if (!Regex.IsMatch(text, @"^[+-]?(\d+(\.\d*)?|\.\d+)$")) return PineValue.Na;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? PineValue.NumberValue(number) : PineValue.Na;
        });
        Register("str.format", (ctx, args) => PineMessageFormat.Format(ctx, args));

        // log.*(message) logs the text as written; log.*(format, args...) formats it as
        // str.format does. Whether TradingView formats a lone message too is not checked.
        Register("log.info", (ctx, args) => WriteLog(ctx, args, PineLogLevel.Info));
        Register("log.warning", (ctx, args) => WriteLog(ctx, args, PineLogLevel.Warning));
        Register("log.error", (ctx, args) => WriteLog(ctx, args, PineLogLevel.Error));
        Register("str.format_time", (ctx, args) =>
        {
            if (!Present(args, 0, out var timeValue) || double.IsNaN(timeValue.Number)) return PineValue.Na;
            int formatIndex = ParameterIndex(ctx, "format", 1);
            int zoneIndex = ParameterIndex(ctx, "timezone", 2);
            string? format = Present(args, formatIndex, out var formatValue) ? formatValue.AsString : null;
            string? zone = Present(args, zoneIndex, out var zoneValue) ? zoneValue.AsString : null;
            long ms = (long)Math.Truncate(timeValue.Number);
            string effectiveZone = string.IsNullOrEmpty(zone)
                ? PineTimeZones.EffectiveTimeZone(ctx.Options) : zone;
            return PineValue.StringValue(PineDateFormat.Format(ms, format, effectiveZone));
        });
    }

    private static PineValue StringUnary(PineValue[] args, int index, Func<string, string> transform)
    {
        if (index >= args.Length || args[index].IsMissing || args[index].AsString is null) return PineValue.Na;
        return PineValue.StringValue(transform(args[index].AsString!));
    }

    private static PineValue StrTrim(PineValue[] args)
    {
        if (!Present(args, 0, out var value)) return PineValue.StringValue(string.Empty);
        if (value.AsString is null) return PineValue.StringValue(string.Empty);
        string text = value.AsString;
        int start = 0, end = text.Length;
        while (start < end && IsTrimChar(text[start])) start++;
        while (end > start && IsTrimChar(text[end - 1])) end--;
        return PineValue.StringValue(text[start..end]);
    }

    private static bool IsTrimChar(char c) => char.IsWhiteSpace(c) || char.IsControl(c);

    private static PineValue StringBool(PineValue[] args, Func<string, string, bool> test)
    {
        if (!Present(args, 0, out var a) || !Present(args, 1, out var b)) return PineValue.Na;
        if (a.AsString is null || b.AsString is null) return PineValue.Na;
        return PineValue.BoolValue(test(a.AsString, b.AsString));
    }

    private static PineValue StrSubstring(PineValue[] args)
    {
        if (!Present(args, 0, out var source)) return PineValue.Na;
        if (source.AsString is null) return PineValue.Na;
        string text = source.AsString;
        int begin = Present(args, 1, out var beginValue) && !double.IsNaN(beginValue.Number)
            ? (int)Math.Truncate(beginValue.Number) : 0;
        int end = Present(args, 2, out var endValue) && !double.IsNaN(endValue.Number)
            ? (int)Math.Truncate(endValue.Number) : text.Length;
        begin = Math.Clamp(begin, 0, text.Length);
        end = Math.Clamp(end, 0, text.Length);
        if (end <= begin) return PineValue.StringValue(string.Empty);
        return PineValue.StringValue(text[begin..end]);
    }

    private static PineValue StrReplace(PineValue[] args)
    {
        if (!Present(args, 0, out var source) || !Present(args, 1, out var target) ||
            !Present(args, 2, out var replacement)) return PineValue.Na;
        if (source.AsString is null || target.AsString is null || replacement.AsString is null)
            return PineValue.Na;
        string text = source.AsString, needle = target.AsString, repl = replacement.AsString;
        int occurrence = Present(args, 3, out var occValue) && !double.IsNaN(occValue.Number)
            ? (int)Math.Truncate(occValue.Number) : 0;
        if (occurrence < 0 || needle.Length == 0) return PineValue.StringValue(text);
        int index = 0, count = 0;
        while (true)
        {
            int found = text.IndexOf(needle, index, StringComparison.Ordinal);
            if (found < 0) return PineValue.StringValue(text);
            if (count == occurrence)
                return PineValue.StringValue(text[..found] + repl + text[(found + needle.Length)..]);
            count++;
            index = found + needle.Length;
        }
    }

    // A pattern like (a+)+$ can try more ways to match than the bar has time for; one call gets this long.
    private static readonly TimeSpan PatternTimeLimit = TimeSpan.FromMilliseconds(100);

    private static PineValue StrSplit(in PineCallContext ctx, PineValue[] args)
    {
        if (!Present(args, 0, out var source) || !Present(args, 1, out var separator))
            return PineValue.Na;
        if (source.AsString is null || separator.AsString is null) return PineValue.Na;
        string text = source.AsString, sep = separator.AsString;
        var items = new List<PineValue>();
        if (sep.Length == 0)
        {
            foreach (char c in text) items.Add(PineValue.StringValue(c.ToString()));
        }
        else
        {
            int start = 0;
            while (true)
            {
                int found = text.IndexOf(sep, start, StringComparison.Ordinal);
                if (found < 0)
                {
                    items.Add(PineValue.StringValue(text[start..]));
                    break;
                }
                items.Add(PineValue.StringValue(text[start..found]));
                start = found + sep.Length;
            }
        }
        int max = ctx.Options.MaxCollectionElements;
        if (items.Count > max)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The array would hold more than {max.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        return PineValue.ReferenceValue(new PineArray(items, max));
    }

    private static PineValue StrRepeat(PineValue[] args)
    {
        if (!Present(args, 0, out var source)) return PineValue.Na;
        if (source.AsString is null) return PineValue.Na;
        int repeat = Present(args, 1, out var countValue) && !double.IsNaN(countValue.Number)
            ? (int)Math.Truncate(countValue.Number) : 0;
        if (repeat <= 0) return PineValue.StringValue(string.Empty);
        string separator = Present(args, 2, out var sepValue)
            ? (sepValue.AsString ?? string.Empty) : string.Empty;
        PineText.Check((long)repeat * source.AsString.Length + (long)(repeat - 1) * separator.Length);
        var sb = new StringBuilder();
        for (int i = 0; i < repeat; i++)
        {
            if (i > 0) sb.Append(separator);
            sb.Append(source.AsString);
        }
        return PineValue.StringValue(sb.ToString());
    }

    private static PineValue StrToString(in PineCallContext ctx, PineValue[] args)
    {
        if (!Present(args, 0, out var value)) return PineValue.StringValue("NaN");
        var kind = PineOps.KindOf(ArgType(ctx, 0));
        if (kind == PineTypeKind.String && value.AsString is null) return PineValue.StringValue("NaN");
        if (kind == PineTypeKind.String) return PineValue.StringValue(value.AsString);
        if (kind is PineTypeKind.Enum or PineTypeKind.AnyEnum)
            return PineValue.StringValue(value.Reference is PineEnumValue enumValue ? enumValue.Title : "NaN");
        if (kind == PineTypeKind.Bool)
            return PineValue.StringValue(double.IsNaN(value.Number) ? "NaN" : value.Number != 0 ? "true" : "false");
        if (kind is PineTypeKind.Array or PineTypeKind.Matrix)
            return PineValue.StringValue("[]");
        string? format = null;
        string? constantName = null;
        if (Present(args, 1, out var formatValue))
        {
            if (formatValue.AsString is { } pattern) format = pattern;
            else if (!double.IsNaN(formatValue.Number))
                constantName = ConstantNameForValue(formatValue.Number);
        }
        if (double.IsNaN(value.Number))
        {
            if (constantName == "format.percent") return PineValue.StringValue("NaN%");
            return PineValue.StringValue("NaN");
        }
        if (constantName == "format.percent")
            return PineValue.StringValue(PineNumberFormat.Percent(value.Number));
        if (constantName == "format.volume")
            return PineValue.StringValue(PineNumberFormat.Volume(value.Number));
        if (constantName == "format.mintick")
            return PineValue.StringValue(PineNumberFormat.Mintick(value.Number,
                ctx.Options.SymbolInfo?.Mintick ?? ctx.Options.MinTick));
        if (format is not null) return PineValue.StringValue(PineNumberFormat.Pattern(value.Number, format));
        return PineValue.StringValue(PineNumberFormat.Default(value.Number, kind == PineTypeKind.Int));
    }

    private static PineValue WriteLog(in PineCallContext ctx, PineValue[] args, PineLogLevel level)
    {
        if (!Present(args, 0, out var first) || first.AsString is null) return PineValue.Na;
        bool formatted = false;
        for (int i = 1; i < args.Length; i++)
            if (!args[i].IsMissing) { formatted = true; break; }
        string message = formatted ? PineMessageFormat.Format(ctx, args).AsString ?? "" : first.AsString;
        ctx.Run.Plots.Log(ctx.BarIndex, ctx.Bar.Time, level, message);
        return PineValue.Na;
    }
}
