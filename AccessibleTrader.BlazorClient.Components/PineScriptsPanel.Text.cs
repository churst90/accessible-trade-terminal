using System.Globalization;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.BlazorClient.Components;

public partial class PineScriptsPanel
{
    private static string Plural(int n, string one, string many) =>
        n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);

    private static int InputCount(IndicatorMetadata meta) =>
        meta.Parameters.Count(p => p.InputKind != null);

    private static int KindCount(IndicatorMetadata meta, params string[] kinds) =>
        meta.Components.Count(c => c.PineKind is not null && kinds.Contains(c.PineKind, StringComparer.Ordinal));

    private static List<string> BuildPassCounts(PineIndicatorProvider provider, IndicatorMetadata meta)
    {
        int inputs = InputCount(meta);
        int plots = KindCount(meta, "plot");
        int levels = provider.LevelCount;
        int fills = KindCount(meta, "fill");
        int backgrounds = KindCount(meta, "bgcolor");
        int barColours = KindCount(meta, "barcolor");
        int markers = KindCount(meta, "shape", "char", "arrow");
        int candles = KindCount(meta, "candle");
        int ohlc = KindCount(meta, "ohlcbar");
        int alerts = KindCount(meta, "alert");

        var items = new List<string>();
        if (inputs > 0) items.Add(Plural(inputs, "input", "inputs"));
        if (plots > 0) items.Add(Plural(plots, "plot", "plots"));
        if (levels > 0) items.Add(Plural(levels, "level", "levels"));
        if (fills > 0) items.Add(Plural(fills, "fill", "fills"));
        if (backgrounds > 0) items.Add(Plural(backgrounds, "background colour", "background colours"));
        if (barColours > 0) items.Add(Plural(barColours, "bar colour", "bar colours"));
        if (markers > 0) items.Add(Plural(markers, "marker", "markers"));
        if (candles > 0) items.Add(Plural(candles, "script candle", "script candles"));
        if (ohlc > 0) items.Add(Plural(ohlc, "OHLC bar", "OHLC bars"));
        if (alerts > 0) items.Add(Plural(alerts, "alert condition", "alert conditions"));
        return items;
    }

    private static List<string> BuildDrawItems(PineIndicatorProvider provider, IndicatorMetadata meta)
    {
        var items = new List<string>();
        int inputs = InputCount(meta);
        if (inputs > 0) items.Add(Plural(inputs, "input", "inputs"));

        var plotNames = meta.Components
            .Where(c => c.PineKind == "plot")
            .Select(c => string.IsNullOrWhiteSpace(c.DisplayName) ? c.Name : c.DisplayName!)
            .ToList();
        if (plotNames.Count > 0)
        {
            string label = Plural(plotNames.Count, "plot", "plots");
            items.Add($"{label}: {string.Join(", ", plotNames)}");
        }

        int levels = provider.LevelCount;
        if (levels > 0) items.Add(Plural(levels, "level", "levels"));
        int fills = KindCount(meta, "fill");
        if (fills > 0) items.Add(Plural(fills, "fill", "fills"));
        int backgrounds = KindCount(meta, "bgcolor");
        if (backgrounds > 0) items.Add(Plural(backgrounds, "background colour", "background colours"));
        int barColours = KindCount(meta, "barcolor");
        if (barColours > 0) items.Add(Plural(barColours, "bar colour", "bar colours"));
        int markers = KindCount(meta, "shape", "char", "arrow");
        if (markers > 0) items.Add(Plural(markers, "marker", "markers"));
        int candles = KindCount(meta, "candle");
        if (candles > 0) items.Add(Plural(candles, "script candle", "script candles"));
        int ohlc = KindCount(meta, "ohlcbar");
        if (ohlc > 0) items.Add(Plural(ohlc, "OHLC bar", "OHLC bars"));
        int alerts = KindCount(meta, "alert");
        if (alerts > 0) items.Add(Plural(alerts, "alert condition", "alert conditions"));
        return items;
    }
}
