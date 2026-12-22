namespace AccessibleTrader.Core.PineScript.Runtime;

internal sealed class PineRunContext
{
    public required int Version { get; init; }
    public required PineRuntimeOptions Options { get; init; }
    public required PinePlotRecorder Plots { get; init; }
    public required PineRunner Runner { get; init; }

    public int BarIndex { get; set; }
    public PineBar CurrentBar { get; set; }
    public bool IsHistory { get; set; }
    public bool IsNew { get; set; }
    public bool IsConfirmed { get; set; }
    public bool IsLast { get; set; }
    public bool IsLastConfirmedHistory { get; set; }
    public PineCompletion PendingCompletion { get; set; }

    public string? IndicatorTitle { get; set; }
    public bool Overlay { get; set; }
    public int? MaxBarsBack { get; set; }

    public PineValue ReadBarSeries(string name, int offset)
    {
        if (offset < 0) return PineValue.Na;
        if (offset == 0) return FromBar(name, CurrentBar);
        int index = BarIndex - offset;
        var committed = Runner.CommittedBars;
        if (index < 0 || index >= committed.Count) return PineValue.Na;
        return FromBar(name, committed[index]);
    }

    private static PineValue FromBar(string name, PineBar bar) => name switch
    {
        "open" => PineValue.NumberValue(bar.Open),
        "high" => PineValue.NumberValue(bar.High),
        "low" => PineValue.NumberValue(bar.Low),
        "close" => PineValue.NumberValue(bar.Close),
        "volume" => PineValue.NumberValue(bar.Volume),
        "time" => PineValue.NumberValue(bar.Time),
        "hl2" => PineValue.NumberValue((bar.High + bar.Low) / 2),
        "hlc3" => PineValue.NumberValue((bar.High + bar.Low + bar.Close) / 3),
        "ohlc4" => PineValue.NumberValue((bar.Open + bar.High + bar.Low + bar.Close) / 4),
        "hlcc4" => PineValue.NumberValue((bar.High + bar.Low + bar.Close + bar.Close) / 4),
        _ => PineValue.Na,
    };

    public PineValue ReadBarState(string name) => name switch
    {
        "barstate.isfirst" => PineValue.BoolValue(BarIndex == 0),
        "barstate.islast" => PineValue.BoolValue(IsLast),
        "barstate.ishistory" => PineValue.BoolValue(IsHistory),
        "barstate.isrealtime" => PineValue.BoolValue(!IsHistory),
        "barstate.isnew" => PineValue.BoolValue(IsNew),
        "barstate.isconfirmed" => PineValue.BoolValue(IsConfirmed),
        "barstate.islastconfirmedhistory" => PineValue.BoolValue(IsLastConfirmedHistory),
        _ => PineValue.Na,
    };

    public static bool IsBarSeriesName(string name) => name is
        "open" or "high" or "low" or "close" or "volume" or "time"
        or "hl2" or "hlc3" or "ohlc4" or "hlcc4";
}
