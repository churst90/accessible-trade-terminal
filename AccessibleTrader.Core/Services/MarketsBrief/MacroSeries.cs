namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One published value of a figure, on the day it applies to (not the day it was fetched).</summary>
    public readonly record struct MacroPoint(DateOnly Date, double Value);

    /// <summary>A change of a step series such as a policy rate: from one value to another on a day.</summary>
    public readonly record struct MacroStep(DateOnly Date, double From, double To)
    {
        public double Size => To - From;
    }

    /// <summary>
    /// One figure's recent history, oldest first, as read from the agency that publishes it. The
    /// readers keep enough history for every sentence the pages say ("since when", "a month ago"), so
    /// the server keeps no state of its own beyond the last good copy.
    /// </summary>
    public sealed class MacroSeries
    {
        public MacroSeries(string id, IEnumerable<MacroPoint> points)
        {
            Id = id;
            // Sorted by day, one value a day (the last one read wins), so every lookup below can trust the order.
            Points = points
                .GroupBy(p => p.Date)
                .Select(g => g.Last())
                .OrderBy(p => p.Date)
                .ToList();
        }

        public string Id { get; }

        public IReadOnlyList<MacroPoint> Points { get; }

        public MacroPoint? Latest => Points.Count == 0 ? null : Points[^1];

        /// <summary>The value that applied on a day: the last point on or before it, or null before the first.</summary>
        public MacroPoint? OnOrBefore(DateOnly day)
        {
            MacroPoint? found = null;
            foreach (var p in Points)
            {
                if (p.Date > day) break;
                found = p;
            }
            return found;
        }

        /// <summary>The point published before the latest one (yesterday's figure for a daily series).</summary>
        public MacroPoint? BeforeLatest => Points.Count < 2 ? null : Points[^2];

        /// <summary>
        /// Latest minus the value that applied the given number of days before the latest point, or
        /// null when the history does not reach back that far.
        /// </summary>
        public double? ChangeOver(int days)
        {
            if (Latest is not { } latest) return null;
            if (OnOrBefore(latest.Date.AddDays(-days)) is not { } then) return null;
            return latest.Value - then.Value;
        }

        /// <summary>
        /// The most recent day the value changed, for step series (policy rates). Null when the whole
        /// history holds one value: the change is older than what was read.
        /// </summary>
        public MacroStep? LastStep(double tolerance = 1e-9)
        {
            for (int i = Points.Count - 1; i > 0; i--)
            {
                if (Math.Abs(Points[i].Value - Points[i - 1].Value) > tolerance)
                    return new MacroStep(Points[i].Date, Points[i - 1].Value, Points[i].Value);
            }
            return null;
        }
    }

    /// <summary>Two series read on the same days, such as a yield curve's 10-year and 2-year.</summary>
    public static class MacroSpread
    {
        /// <summary>
        /// Long minus short on every day both were published, oldest first. Days only one of them has are
        /// left out rather than filled in.
        /// </summary>
        public static IReadOnlyList<MacroPoint> Of(MacroSeries longEnd, MacroSeries shortEnd)
        {
            var shortByDay = shortEnd.Points.ToDictionary(p => p.Date, p => p.Value);
            return longEnd.Points
                .Where(p => shortByDay.ContainsKey(p.Date))
                .Select(p => new MacroPoint(p.Date, p.Value - shortByDay[p.Date]))
                .ToList();
        }

        /// <summary>
        /// The first day of the current run with the same sign as the latest spread (inverted, below zero,
        /// or normal, zero and above), or null when there are no shared days. When every day read has the
        /// same sign, the start is the first day read and <paramref name="olderThanHistory"/> is true.
        /// </summary>
        public static DateOnly? CurrentRunStart(IReadOnlyList<MacroPoint> spread, out bool olderThanHistory)
        {
            olderThanHistory = false;
            if (spread.Count == 0) return null;
            bool inverted = spread[^1].Value < 0;
            for (int i = spread.Count - 2; i >= 0; i--)
            {
                if (spread[i].Value < 0 != inverted)
                    return spread[i + 1].Date;
            }
            olderThanHistory = true;
            return spread[0].Date;
        }
    }
}
