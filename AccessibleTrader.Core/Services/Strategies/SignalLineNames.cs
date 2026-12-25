using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Services.Strategies;

/// <summary>
/// A signal line as a person names it, from the catalog alone ("Price close", "SMA (period 50)",
/// "MACD Signal"). One spelling for the strategy builder's condition tree and for the outline's
/// sentences. The builder asks the chart for an instance's own name first and passes it in.
/// </summary>
public static class SignalLineNames
{
    /// <summary>"weekly", "4-hour": a timeframe as a row says it ("[1w]" was read "1 w").</summary>
    public static string TimeframeWord(string? tf) => tf switch
    {
        null or "" => "",
        "5m" => "5-minute", "15m" => "15-minute", "30m" => "30-minute",
        "1h" => "hourly", "4h" => "4-hour", "1d" => "daily", "1w" => "weekly",
        _ => tf
    };

    /// <summary>
    /// The line's name, or null when the id is empty or the catalog does not know it.
    /// <paramref name="instanceName"/> replaces the indicator part when the line is bound to an
    /// indicator on the chart; the component is added only when the indicator has several lines.
    /// </summary>
    public static string? Name(
        ISignalCatalog? catalog,
        string? descriptorId,
        IReadOnlyDictionary<string, double>? parameters,
        string? instanceName = null)
    {
        var desc = string.IsNullOrEmpty(descriptorId) || catalog == null ? null : catalog.GetById(descriptorId);
        if (desc == null) return null;
        switch ((desc.IndicatorCode.ToUpperInvariant(), desc.ComponentName.ToLowerInvariant()))
        {
            case ("CANDLES", "body"):       return "Price close";
            case ("CANDLES", "upper_wick"): return "Price high";
            case ("CANDLES", "lower_wick"): return "Price low";
            case ("PRICE", "line"):         return "Price";
            case ("VOLUME", "volume"):      return "Volume";
        }

        int sep = desc.DisplayLabel.IndexOf(" — ", StringComparison.Ordinal);
        string indicator = instanceName != null ? instanceName
            : (sep > 0 ? desc.DisplayLabel[..sep] : desc.IndicatorCode)
              + (parameters is { Count: > 0 } ? $" ({ConditionEvaluator.DescribeParameters(parameters)})" : "");
        string component = sep > 0 ? desc.DisplayLabel[(sep + 3)..] : desc.ComponentName;
        return catalog!.GetForIndicator(desc.IndicatorCode).Count > 1 ? $"{indicator} {component}" : indicator;
    }

    /// <summary><see cref="Name"/> with ", weekly" and the like when a timeframe is set; null when unknown.</summary>
    public static string? NameWithTimeframe(
        ISignalCatalog? catalog, string? descriptorId, IReadOnlyDictionary<string, double>? parameters, string? timeframe)
    {
        var name = Name(catalog, descriptorId, parameters);
        return name == null || string.IsNullOrEmpty(timeframe) ? name : $"{name}, {TimeframeWord(timeframe)}";
    }
}
