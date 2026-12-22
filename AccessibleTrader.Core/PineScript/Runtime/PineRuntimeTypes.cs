using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed class PineRuntimeOptions
{
    public int TimeframeMultiplier { get; init; } = 60;
    public string TimeframePeriod { get; init; } = "60";
    public double MinTick { get; init; } = double.NaN;
    public string TimeZone { get; init; } = "Etc/UTC";
    public IReadOnlyDictionary<string, object?>? InputOverrides { get; init; }
    public CancellationToken CancellationToken { get; init; }
    public int MaxStepsPerBar { get; init; } = 2_000_000;
    public int MaxCollectionElements { get; init; } = 100_000;
    public int MaxHistory { get; init; } = 5_000;
    public TimeSpan HistoryTimeBudget { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan UpdateTimeBudget { get; init; } = TimeSpan.FromMilliseconds(100);
    // Tests only: lower every built-in through the registry, so the fast paths can be checked against it.
    internal bool DisableFastPaths { get; init; }
}

public static class PineErrorCodes
{
    public const string ArrayIndexOutOfRange = "PINE3001";
    public const string ArrayIndexNa = "PINE3002";
    public const string MatrixIndexOutOfRange = "PINE3003";
    public const string CollectionTooLarge = "PINE3004";
    public const string HistoryTooDeep = "PINE3005";
    public const string ScriptError = "PINE3006";
    public const string StepBudget = "PINE3007";
    public const string TimeBudget = "PINE3008";
    public const string Cancelled = "PINE3009";
    public const string NaObjectField = "PINE3010";
    public const string NaCollection = "PINE3011";
    public const string MatrixSizeNegative = "PINE3012";
}

public sealed class PineRuntimeException : Exception
{
    private readonly string _baseMessage;

    public PineRuntimeException(string code, string message) : base(message)
    {
        Code = code;
        _baseMessage = message;
    }

    public string Code { get; }
    public int BarIndex { get; internal set; } = -1;
    public int Line { get; internal set; } = -1;
    public int Column { get; internal set; } = -1;

    public override string Message
    {
        get
        {
            if (BarIndex < 0) return _baseMessage;
            string text = _baseMessage.TrimEnd('.');
            return $"{text}, on bar {BarIndex.ToString("N0", CultureInfo.InvariantCulture)}.";
        }
    }

    internal void Locate(int barIndex, int line, int column)
    {
        if (BarIndex < 0) BarIndex = barIndex;
        if (Line < 0) Line = line;
        if (Column < 0) Column = column;
    }
}

public sealed record PineRuntimeError(string Code, string Message, int BarIndex, int Line, int Column);

public sealed class PineUnsupported
{
    public PineUnsupported(string name, Syntax.SourceSpan span)
    {
        Name = name;
        Span = span;
    }

    public string Name { get; }
    public Syntax.SourceSpan Span { get; }
    public string Message => $"{Name} is not available in the terminal yet.";
}

public sealed class PineLoweringResult
{
    internal PineLoweringResult(PineProgram? program, IReadOnlyList<PineUnsupported> unsupported)
    {
        Program = program;
        Unsupported = unsupported;
    }

    internal PineProgram? Program { get; }
    public IReadOnlyList<PineUnsupported> Unsupported { get; }
    public bool Succeeded => Unsupported.Count == 0 && Program is not null;
}

public enum PinePlotKind
{
    Line,
    Shape,
    Character,
    Arrow,
    AlertCondition,
}

public sealed record PineLevel(string Title, double Price);

public sealed class PinePlotSeries
{
    internal readonly List<double> InternalValues = new();

    public string Title { get; internal set; } = string.Empty;
    public PinePlotKind Kind { get; internal set; } = PinePlotKind.Line;
    public IReadOnlyList<double> Values => InternalValues;
}

public sealed class PinePlotRecorder
{
    private readonly List<PinePlotSeries> _series = new();

    public IReadOnlyList<PinePlotSeries> Series => _series;
    public int PlotCount => _series.Count;

    internal void Record(int plotId, string? title, int barIndex, double value,
        PinePlotKind kind = PinePlotKind.Line)
    {
        while (_series.Count <= plotId)
            _series.Add(new PinePlotSeries { Title = $"Plot {_series.Count + 1}", Kind = kind });
        var series = _series[plotId];
        series.Kind = kind;
        if (!string.IsNullOrEmpty(title) && series.Title.StartsWith("Plot ", StringComparison.Ordinal))
            series.Title = title!;
        var values = series.InternalValues;
        while (values.Count <= barIndex) values.Add(double.NaN);
        values[barIndex] = value;
    }
}

internal static class PineTimeWords
{
    public static string Describe(TimeSpan span, bool history)
    {
        string what = history ? "The history run" : "The update";
        if (span.TotalSeconds >= 1)
            return $"{what} took more than {(long)Math.Round(span.TotalSeconds)} seconds";
        return $"{what} took more than {(long)Math.Round(span.TotalMilliseconds)} milliseconds";
    }
}
