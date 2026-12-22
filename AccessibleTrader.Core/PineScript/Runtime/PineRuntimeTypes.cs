namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed class PineRuntimeOptions
{
    public int TimeframeMultiplier { get; init; } = 60;
    public string TimeframePeriod { get; init; } = "60";
    public IReadOnlyDictionary<string, object?>? InputOverrides { get; init; }
    public CancellationToken CancellationToken { get; init; }
}

public sealed class PineRuntimeException : Exception
{
    public PineRuntimeException(string message) : base(message)
    {
    }
}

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

public sealed class PinePlotSeries
{
    internal readonly List<double> InternalValues = new();

    public string Title { get; internal set; } = string.Empty;
    public IReadOnlyList<double> Values => InternalValues;
}

public sealed class PinePlotRecorder
{
    private readonly List<PinePlotSeries> _series = new();

    public IReadOnlyList<PinePlotSeries> Series => _series;
    public int PlotCount => _series.Count;

    internal void Record(int plotId, string? title, int barIndex, double value)
    {
        while (_series.Count <= plotId)
            _series.Add(new PinePlotSeries { Title = $"Plot {_series.Count + 1}" });
        var series = _series[plotId];
        if (!string.IsNullOrEmpty(title) && series.Title.StartsWith("Plot ", StringComparison.Ordinal))
            series.Title = title!;
        var values = series.InternalValues;
        while (values.Count <= barIndex) values.Add(double.NaN);
        values[barIndex] = value;
    }
}
