using System.Globalization;
using AccessibleTrader.Core.Services.MarketEvents;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One release or decision in the calendar: every cell already in words, none empty.</summary>
    public sealed record MarketsCalendarRow(string What, string When, string Previous, string Actual);

    /// <summary>One day with releases. <see cref="Id"/> is its heading's id, which its table is labelled by.</summary>
    public sealed record MarketsCalendarDay(string Date, string Id, string Heading, IReadOnlyList<MarketsCalendarRow> Rows);

    /// <summary>One week from its Monday. A week with nothing keeps its heading and has no days.</summary>
    public sealed record MarketsCalendarWeek(string Monday, string Id, string Heading, IReadOnlyList<MarketsCalendarDay> Days);

    /// <summary>
    /// The economic calendar page (docs/MARKETS_SITE_DESIGN.md, "Calendar"): this week from its Monday
    /// and the three after, the same events as "Coming up" (US inflation, jobs, growth and producer
    /// prices, the Fed and the other central banks' decisions).
    ///
    /// <para>
    /// Figures come from the shipped US events seed, which stops at the day it was generated: a past
    /// release with no figure says to see its publisher, never "Not out yet", and Previous is only the
    /// release just before, never an older figure passed off as the latest. A central bank's Previous
    /// is its rate now (from the big picture's table) while the decision is still ahead.
    /// </para>
    /// </summary>
    public static class MarketsCalendar
    {
        public const int Weeks = 4;
        public const string NotOutYet = "Not out yet";
        public const string NoTime = "Time not announced";

        public static IReadOnlyList<MarketsCalendarWeek> Build(
            DateTime nowUtc,
            IReadOnlyList<CentralBankRow> rates,
            IEnumerable<MarketEvent>? usEvents = null,
            IEnumerable<CentralBankMeetingList>? meetings = null)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var monday = Monday(DateOnly.FromDateTime(nowUtc));
            var end = monday.AddDays(7 * Weeks);
            var entries = Entries(nowUtc, rates, usEvents, meetings, monday, end);

            var weeks = new List<MarketsCalendarWeek>();
            for (var w = monday; w < end; w = w.AddDays(7))
            {
                var days = entries
                    .Where(x => x.Date >= w && x.Date < w.AddDays(7))
                    .GroupBy(x => x.Date)
                    .OrderBy(g => g.Key)
                    .Select(g => new MarketsCalendarDay(Iso(g.Key), "day-" + Iso(g.Key), MarketsWords.Day(g.Key),
                        g.OrderBy(x => x.At ?? DateTime.MaxValue).Select(x => x.Row).ToList()))
                    .ToList();
                weeks.Add(new MarketsCalendarWeek(Iso(w), "week-" + Iso(w), "Week of " + MarketsWords.Day(w), days));
            }
            return weeks;
        }

        /// <summary>The Monday of <paramref name="day"/>'s week.</summary>
        internal static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

        /// <summary>One release or decision with its day, its moment when announced, and a fixed id for the calendar file.</summary>
        internal sealed record Entry(DateOnly Date, DateTime? At, string Uid, MarketsCalendarRow Row);

        /// <summary>Every release and decision from <paramref name="from"/> up to, not including, <paramref name="end"/>.</summary>
        internal static List<Entry> Entries(
            DateTime nowUtc,
            IReadOnlyList<CentralBankRow> rates,
            IEnumerable<MarketEvent>? usEvents,
            IEnumerable<CentralBankMeetingList>? meetings,
            DateOnly from,
            DateOnly end)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var today = DateOnly.FromDateTime(nowUtc);
            var entries = new List<Entry>();

            var us = (usEvents ?? MarketEventSeed.Load().Events)
                .Where(e => e.Importance == MarketEventImportance.High && ComingUp.UsName(e) is not null)
                .OrderBy(e => e.MomentUtc)
                .ToList();
            foreach (var e in us.Where(e => e.Date >= from && e.Date < end))
            {
                DateTime? at = e.Precision == MarketEventPrecision.Exact ? e.MomentUtc : null;
                bool ahead = at is { } t ? t > nowUtc : e.Date >= today;
                string when = at is { } m ? MarketsWords.Time(m, e.Date) : NoTime;
                MarketsCalendarRow row;
                if (Source(e) == "fomc")
                {
                    row = BankRow(ComingUp.UsName(e)!, when, ahead, e.Date, rates.FirstOrDefault(r => r.Id == "fed"), "the Federal Reserve");
                }
                else
                {
                    var before = us.LastOrDefault(p => Source(p) == Source(e) && p.Date < e.Date);
                    string previous = before is not null && Figure(before) is { } p ? p : MarketsTables.NotAvailable;
                    string actual = Figure(e) ?? (ahead ? NotOutYet : "See the " + Publisher(e));
                    row = new MarketsCalendarRow(Capitalise(ComingUp.UsName(e)!), when, previous, actual);
                }
                entries.Add(new Entry(e.Date, at, e.Id, row));
            }

            foreach (var list in meetings ?? CentralBankMeetings.Load())
                foreach (var d in list.Decisions.Where(d => d.Date >= from && d.Date < end))
                {
                    bool ahead = d.MomentUtc is { } t ? t > nowUtc : d.Date >= today;
                    string when = d.MomentUtc is { } m ? MarketsWords.Time(m, d.Date) : NoTime;
                    entries.Add(new Entry(d.Date, d.MomentUtc, $"{d.BankId}-{Iso(d.Date)}",
                        BankRow(d.What, when, ahead, d.Date, rates.FirstOrDefault(r => r.Id == d.BankId), list.Bank.Name)));
                }
            return entries;
        }

        /// <summary>
        /// A rate decision: while it is ahead, Previous is the rate now; once past, Actual is the rate
        /// if the table's figure is dated on or after the decision, else see the bank.
        /// </summary>
        private static MarketsCalendarRow BankRow(string what, string when, bool ahead, DateOnly day, CentralBankRow? rate, string bank)
        {
            bool known = rate is not null && rate.Rate != MarketsTables.NotAvailable;
            if (ahead)
                return new MarketsCalendarRow(Capitalise(what), when, known ? rate!.Rate : MarketsTables.NotAvailable, NotOutYet);
            bool decided = known && rate!.AsOf is { } asOf && string.CompareOrdinal(asOf, Iso(day)) >= 0;
            return new MarketsCalendarRow(Capitalise(what), when, MarketsTables.NotAvailable,
                decided ? rate!.Rate : "See " + bank);
        }

        /// <summary>The published figure in words, or null when the data has none (PPI never does).</summary>
        internal static string? Figure(MarketEvent e)
        {
            if (e.Figures is not { } figures) return null;
            MarketEventFigure? Find(string name) => figures.Figures.FirstOrDefault(f => f.Name == name);
            switch (Source(e))
            {
                case "cpi" when Find("CPI")?.Actual is double cpi:
                    return Find("core CPI")?.Actual is double core
                        ? $"Prices {Move(cpi)} in the month; core prices {Move(core)}"
                        : $"Prices {Move(cpi)} in the month";
                case "nfp" when Find("payrolls")?.Actual is double jobs:
                    string payrolls = Math.Round(jobs) == 0 ? "Payrolls unchanged" : $"Payrolls {(jobs > 0 ? "up" : "down")} {Thousands(Math.Abs(jobs))}";
                    return Find("unemployment")?.Actual is double rate
                        ? $"{payrolls}; unemployment {rate.ToString("F1", CultureInfo.InvariantCulture)}%"
                        : payrolls;
                case "gdp" when Find("GDP")?.Actual is double growth:
                    string estimate = figures.EstimateNumber switch { 1 => " (first estimate)", 2 => " (second estimate)", 3 => " (third estimate)", _ => "" };
                    double g = Math.Round(growth, 1);
                    return g == 0
                        ? $"Flat, 0.0% at an annual rate{estimate}"
                        : $"{(g < 0 ? "Shrank" : "Grew")} {Math.Abs(g).ToString("F1", CultureInfo.InvariantCulture)}% at an annual rate{estimate}";
                default:
                    return null;
            }
        }

        /// <summary>"up 0.3%", "down 0.1%" or "unchanged", a month's change to one decimal.</summary>
        private static string Move(double pct)
            => Math.Round(pct, 1) == 0 ? "unchanged" : (pct > 0 ? "up " : "down ") + Math.Abs(pct).ToString("F1", CultureInfo.InvariantCulture) + "%";

        /// <summary>"64 thousand", "1.2 million".</summary>
        private static string Thousands(double k)
            => k >= 1000 ? (k / 1000).ToString("0.#", CultureInfo.InvariantCulture) + " million"
                         : Math.Round(k).ToString("F0", CultureInfo.InvariantCulture) + " thousand";

        private static string Publisher(MarketEvent e) => Source(e) == "gdp" ? "Bureau of Economic Analysis" : "Bureau of Labor Statistics";

        private static string Source(MarketEvent e) => e.Id.IndexOf('-') is var dash and >= 0 ? e.Id[..dash] : e.Id;

        private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
