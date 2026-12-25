using System.Runtime.CompilerServices;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// A script series' drawings, carried on its data buffer the way the stop state is (IndicatorOrchestrator stamps
/// both after every run). Kept beside the buffer rather than on it so the SDK type does not change; a buffer copied
/// somewhere else has none, which reads as no drawings.
/// </summary>
public static class ScriptDrawingStamp
{
    private sealed record Entry(ScriptDrawings Closed, ScriptDrawings Current);

    private static readonly ConditionalWeakTable<SeriesDataBuffer, Entry> Stamps = new();

    public static void Set(SeriesDataBuffer buffer, ScriptDrawings closed, ScriptDrawings current)
    {
        if (closed.IsEmpty && current.IsEmpty) Stamps.Remove(buffer);
        else Stamps.AddOrUpdate(buffer, new Entry(closed, current));
    }

    public static void Clear(SeriesDataBuffer buffer) => Stamps.Remove(buffer);

    /// <summary>What was there when the last bar closed: what is read out and listed.</summary>
    public static ScriptDrawings Closed(SeriesDataBuffer? buffer) =>
        buffer is not null && Stamps.TryGetValue(buffer, out var entry) ? entry.Closed : ScriptDrawings.Empty;

    /// <summary>That plus the forming bar's: what is painted.</summary>
    public static ScriptDrawings Current(SeriesDataBuffer? buffer) =>
        buffer is not null && Stamps.TryGetValue(buffer, out var entry) ? entry.Current : ScriptDrawings.Empty;
}
