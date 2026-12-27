namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// Every figure the markets pages show, as last read. Built once a day for everyone; a series a
    /// source failed to give keeps its last good copy, and its date says how old it is.
    /// </summary>
    public sealed class MarketsSnapshot
    {
        private readonly IReadOnlyDictionary<string, MacroSeries> _series;

        public MarketsSnapshot(DateOnly day, IEnumerable<MacroSeries> series)
        {
            Day = day;
            _series = series.ToDictionary(s => s.Id, StringComparer.Ordinal);
        }

        /// <summary>The day the snapshot was built (UTC): "today" for every sentence about the last day.</summary>
        public DateOnly Day { get; }

        public IEnumerable<MacroSeries> AllSeries => _series.Values;

        /// <summary>The series with this id, or null when it was never read or holds no points.</summary>
        public MacroSeries? Get(string id)
            => _series.TryGetValue(id, out var s) && s.Points.Count > 0 ? s : null;

        /// <summary>The newest date of any figure: the "Figures as of" line.</summary>
        public DateOnly? AsOf
            => _series.Values.Select(s => s.Latest?.Date).Where(d => d is not null).Max();
    }
}
