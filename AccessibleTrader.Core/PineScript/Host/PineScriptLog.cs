using AccessibleTrader.Core.PineScript.Runtime;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>One log.* message as the script panel shows it: the bar it ran on, the chart, the
/// level and the text.</summary>
public sealed record PineLogEntry(DateTime BarTimeUtc, string Chart, PineLogLevel Level, string Message);

/// <summary>
/// The messages one imported script wrote with log.info, log.warning and log.error, across every
/// chart it is on, newest first and capped at <see cref="MaxEntries"/>. Held by
/// <see cref="PineScriptLibrary"/> so an edit to the source keeps it. Not saved: it lasts the
/// session, and a chart's next full calculation writes its messages again.
/// </summary>
public sealed class PineScriptLog
{
    public const int MaxEntries = 500;

    private sealed record Item(string ChartKey, PineLogEntry Entry, long Order);

    private readonly object _sync = new();
    private readonly List<Item> _items = new();
    private long _order;
    private bool _errorSaid;

    /// <summary>Raised after the entries change, outside the lock.</summary>
    public event Action? Changed;

    /// <summary>Newest bar first; on one bar, the later call first.</summary>
    public IReadOnlyList<PineLogEntry> Entries
    {
        get
        {
            lock (_sync)
                return _items.OrderByDescending(i => i.Entry.BarTimeUtc).ThenByDescending(i => i.Order)
                    .Select(i => i.Entry).ToList();
        }
    }

    public void Clear()
    {
        lock (_sync) _items.Clear();
        Changed?.Invoke();
    }

    /// <summary>
    /// A run on one chart (<paramref name="chartKey"/>: chart and input values) wrote
    /// <paramref name="messages"/>: its entries from <paramref name="fromBarUtc"/> on are replaced
    /// with the messages from that bar on. A full calculation passes its first bar, a live update
    /// the first bar it ran again. True the first time an error-level message arrives in this
    /// session, which is when the script's owner says so.
    /// </summary>
    internal bool Replace(string chartKey, string chart, DateTime fromBarUtc, IReadOnlyList<PineLogMessage> messages)
    {
        bool firstError = false;
        bool changed;
        lock (_sync)
        {
            int before = _items.Count;
            _items.RemoveAll(i => i.ChartKey == chartKey && i.Entry.BarTimeUtc >= fromBarUtc);
            changed = _items.Count != before;
            foreach (var m in messages)
            {
                var at = DateTimeOffset.FromUnixTimeMilliseconds(m.BarTime).UtcDateTime;
                if (at < fromBarUtc) continue;
                _items.Add(new Item(chartKey, new PineLogEntry(at, chart, m.Level, m.Message), ++_order));
                changed = true;
                if (m.Level == PineLogLevel.Error && !_errorSaid) { _errorSaid = true; firstError = true; }
            }
            if (_items.Count > MaxEntries)
            {
                var keep = _items.OrderByDescending(i => i.Entry.BarTimeUtc).ThenByDescending(i => i.Order)
                    .Take(MaxEntries).ToHashSet();
                _items.RemoveAll(i => !keep.Contains(i));
            }
        }
        if (changed) Changed?.Invoke();
        return firstError;
    }

    internal static string ErrorSentence(string name) =>
        $"{name} wrote an error to its log. Open the script panel, then View log.";
}
